using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Models.ReglasContabilizacion
{
    /// <summary>
    /// Carlos 02/12/26: cobro de la subvención de un curso de la Comunidad de Madrid. El banco trae un ingreso con
    /// «ADMÓN.COMUNIDAD DE MADRID … EST FCCC/2026/9543 - L2 - NUEVA VISION, S.A. …»; la regla saca el expediente
    /// («2026/9543») y le pregunta a la API (GET api/Bancos/SubvencionExpediente) cuenta, delegación, concepto y si
    /// se puede contabilizar (solo los pagos 1 y 2; el final, siempre a mano).
    /// Como las demás reglas que llaman a la API, lo hace de forma síncrona dentro de EsContabilizable: el ViewModel
    /// evalúa las reglas en un hilo del pool (Nesto#498), así que no bloquea la ventana. El texto se mira antes que
    /// nada, de modo que solo se llama a la API con los movimientos que de verdad son de la Comunidad de Madrid.
    /// </summary>
    internal class ReglaSubvencionComunidadMadrid : IReglaContabilizacion
    {
        private static readonly Regex _comunidadMadrid = new(@"COMUNIDAD\s*DE\s*MADRID", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex _expediente = new(@"FCCC\s*/\s*(\d{4})\s*/\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly IBancosService _bancosService;
        private readonly object _candado = new();
        private string? _claveUltimaConsulta;
        private SubvencionExpedienteDTO? _ultimaConsulta;

        public ReglaSubvencionComunidadMadrid(IBancosService bancosService)
        {
            _bancosService = bancosService;
        }

        public string Nombre => "Subvención Comunidad de Madrid";

        /// <summary>«2026/9543» si el movimiento es un ingreso de la Comunidad de Madrid con expediente FCCC; si no, null. Pura.</summary>
        internal static string? ExtraerExpediente(ApunteBancarioDTO? apunteBancario)
        {
            if (apunteBancario is null || apunteBancario.ImporteMovimiento <= 0)
            {
                return null;
            }
            string texto = TextoCompleto(apunteBancario);
            if (!_comunidadMadrid.IsMatch(texto))
            {
                return null;
            }
            Match match = _expediente.Match(texto);
            return match.Success ? $"{match.Groups[1].Value}/{match.Groups[2].Value}" : null;
        }

        /// <summary>Todo el texto del movimiento: referencias y registros de concepto (cada uno con sus dos mitades juntas).</summary>
        private static string TextoCompleto(ApunteBancarioDTO apunteBancario)
        {
            IEnumerable<string?> partes = new[] { apunteBancario.Referencia1, apunteBancario.Referencia2 }
                .Concat(apunteBancario.RegistrosConcepto?.Where(r => r is not null).Select(r => r.ConceptoCompleto) ?? Enumerable.Empty<string>());
            return string.Join(" ", partes.Where(p => !string.IsNullOrWhiteSpace(p)));
        }

        public bool EsContabilizable(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad)
        {
            // Un único movimiento de banco: la subvención entra de uno en uno y el apunte sale solo de él (como Nesto#502)
            if (apuntesBancarios is null || apuntesBancarios.Count() != 1)
            {
                return false;
            }
            ApunteBancarioDTO apunteBancario = apuntesBancarios.First();
            string? expediente = ExtraerExpediente(apunteBancario);
            if (expediente is null)
            {
                return false;
            }
            SubvencionExpedienteDTO? datos = Consultar(apunteBancario, expediente);
            return datos is not null && datos.Contabilizable && !string.IsNullOrWhiteSpace(datos.CuentaSubvencion);
        }

        public ReglaContabilizacionResponse ApuntesContabilizar(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad, BancoDTO banco)
        {
            if (apuntesBancarios is null || !apuntesBancarios.Any())
            {
                return new ReglaContabilizacionResponse();
            }
            ApunteBancarioDTO apunteBancario = apuntesBancarios.First();
            string? expediente = ExtraerExpediente(apunteBancario);
            if (expediente is null)
            {
                return new ReglaContabilizacionResponse();
            }

            // El ViewModel acaba de llamar a EsContabilizable con este mismo movimiento: se reutiliza su respuesta
            SubvencionExpedienteDTO? datos;
            lock (_candado)
            {
                datos = _claveUltimaConsulta == Clave(apunteBancario, expediente) ? _ultimaConsulta : null;
            }
            datos ??= Consultar(apunteBancario, expediente);
            if (datos is null || !datos.Contabilizable || string.IsNullOrWhiteSpace(datos.CuentaSubvencion))
            {
                return new ReglaContabilizacionResponse();
            }

            PreContabilidadDTO linea = BancosViewModel.CrearPrecontabilidadDefecto();
            linea.Diario = "_ConcBanco";
            linea.Cuenta = datos.CuentaSubvencion.Trim();
            string concepto = (datos.ConceptoPropuesto ?? $"Subvención curso {expediente}").Trim();
            linea.Concepto = concepto[..Math.Min(50, concepto.Length)];
            linea.Documento = string.IsNullOrWhiteSpace(datos.Expediente) ? expediente : datos.Expediente.Trim();
            linea.Fecha = new DateOnly(apunteBancario.FechaOperacion.Year, apunteBancario.FechaOperacion.Month, apunteBancario.FechaOperacion.Day);
            linea.Delegacion = datos.Delegacion?.Trim();
            linea.Haber = apunteBancario.ImporteMovimiento; // ingreso: banco al debe (contrapartida), subvención al haber
            linea.Contrapartida = banco.CuentaContable;

            return new ReglaContabilizacionResponse
            {
                Lineas = [linea]
            };
        }

        private SubvencionExpedienteDTO? Consultar(ApunteBancarioDTO apunteBancario, string expediente)
        {
            SubvencionExpedienteDTO? datos = Task.Run(async () => await _bancosService.LeerSubvencionExpediente(
                Constantes.Empresas.EMPRESA_DEFECTO, expediente, apunteBancario.ImporteMovimiento)).GetAwaiter().GetResult();
            lock (_candado)
            {
                _claveUltimaConsulta = Clave(apunteBancario, expediente);
                _ultimaConsulta = datos;
            }
            return datos;
        }

        private static string Clave(ApunteBancarioDTO apunteBancario, string expediente)
            => $"{apunteBancario.Id}|{expediente}|{apunteBancario.ImporteMovimiento}";
    }
}
