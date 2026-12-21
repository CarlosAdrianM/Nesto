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
    /// Embargo de la nómina de un empleado: el cargo del banco salda en la 46500004 el apunte «Embargo …» que deja la nómina.
    ///
    /// Dos formas del movimiento (núcleo común: la línea de la 46500004 al Debe contra el banco, <see cref="CrearLinea"/>):
    /// - Antigua (hasta octubre de 2026): transferencia al Juzgado, 04/002 o 99/067, con el expediente «3202-0000-05-0233-20» o
    ///   «EXP.2300000533» en el tercer registro de concepto. Se reconoce solo por el texto. SIN CAMBIOS.
    /// - Nueva (Carlos 21/12/26, desde noviembre de 2026): pago de tributos al Ayuntamiento, 17/016, «01: TRIBUTOS» y
    ///   «05: 01600054DIS / TRIBUTOS», sin referencias, nombre ni expediente. «01600054DIS» lo llevan también los tributos municipales
    ///   de la empresa (IAE, IBI, basuras, plusvalía), así que el texto NO basta: la regla le pregunta a la API
    ///   (GET api/Bancos/EmbargoNominaPendiente) si en la 46500004 hay UN embargo de nómina de ese importe sin saldar. Si no lo hay, o
    ///   es de empleados distintos con el mismo importe, no es contabilizable (a mano, como cualquier tributo). Como
    ///   <see cref="ReglaSubvencionComunidadMadrid"/>, la llamada es síncrona dentro de EsContabilizable (el ViewModel evalúa las reglas
    ///   en un hilo del pool) y solo se hace con los cargos 17/016 que llevan «01600054DIS». Si la API no responde, EsContabilizable
    ///   lanza: al evaluar la selección el ViewModel se lo traga (botón gris) y al pulsar el botón enseña el error.
    /// </summary>
    internal class ReglaEmbargo : IReglaContabilizacion
    {
        internal const string CUENTA_EMBARGOS = "46500004";
        internal const string MARCA_TRIBUTOS = "01600054DIS";
        /// <summary>Si la API no trae el documento del apunte de nómina.</summary>
        internal const string DOCUMENTO_NOMINA = "NOMINA";

        private static readonly Regex _espacios = new(@"\s+", RegexOptions.CultureInvariant);

        private readonly IBancosService? _bancosService;
        private readonly object _candado = new();
        private string? _claveUltimaConsulta;
        private EmbargoNominaPendienteDTO? _ultimaConsulta;

        /// <param name="bancosService">Para el formato nuevo; sin él, solo se reconoce el antiguo.</param>
        public ReglaEmbargo(IBancosService? bancosService = null)
        {
            _bancosService = bancosService;
        }

        public string Nombre => "Embargos nómina";

        #region Formato nuevo (17/016, «01600054DIS»)

        /// <summary>
        /// Un cargo 17/016 con «01600054DIS» en algún registro de concepto (sin importar espacios ni cómo se partió el texto): puede ser el
        /// embargo o un tributo municipal; lo decide la API. Pura.
        /// </summary>
        internal static bool EsCargoTributos(ApunteBancarioDTO? apunte)
        {
            if (apunte?.RegistrosConcepto is null || apunte.ImporteMovimiento >= 0
                || apunte.ConceptoComun?.Trim() != "17" || apunte.ConceptoPropio?.Trim() != "016")
            {
                return false;
            }
            string texto = string.Concat(apunte.RegistrosConcepto
                .Where(r => r is not null)
                .Select(r => (r.Concepto ?? string.Empty) + (r.Concepto2 ?? string.Empty)))
                .ToUpperInvariant();
            texto = string.Concat(texto.Where(c => !char.IsWhiteSpace(c)));
            return texto.Contains(MARCA_TRIBUTOS);
        }

        /// <summary>Lo que dice la API basta para contabilizar: un único embargo pendiente y con concepto. Pura.</summary>
        internal static bool EsEmbargoPendiente(EmbargoNominaPendienteDTO? datos)
            => datos is not null && datos.Encontrado && !datos.Dudoso && !string.IsNullOrWhiteSpace(datos.Concepto);

        private EmbargoNominaPendienteDTO? Consultar(ApunteBancarioDTO apunteBancario)
        {
            EmbargoNominaPendienteDTO? datos = Task.Run(async () => await _bancosService!.LeerEmbargoNominaPendiente(
                apunteBancario.ImporteMovimiento, apunteBancario.FechaOperacion.Date, Constantes.Empresas.EMPRESA_DEFECTO)).GetAwaiter().GetResult();
            lock (_candado)
            {
                _claveUltimaConsulta = Clave(apunteBancario);
                _ultimaConsulta = datos;
            }
            return datos;
        }

        private static string Clave(ApunteBancarioDTO apunteBancario)
            => $"{apunteBancario.Id}|{apunteBancario.ImporteMovimiento}|{apunteBancario.FechaOperacion:yyyyMMdd}";

        private ReglaContabilizacionResponse ApuntesFormatoNuevo(ApunteBancarioDTO apunteBancario, BancoDTO banco)
        {
            // El ViewModel acaba de llamar a EsContabilizable con este mismo movimiento: se reutiliza su respuesta
            EmbargoNominaPendienteDTO? datos;
            lock (_candado)
            {
                datos = _claveUltimaConsulta == Clave(apunteBancario) ? _ultimaConsulta : null;
            }
            if (datos is null)
            {
                try
                {
                    datos = Consultar(apunteBancario);
                }
                catch (Exception ex)
                {
                    throw new Exception($"No se ha podido buscar el embargo de nómina pendiente: {ex.Message}\nNo se ha contabilizado nada.", ex);
                }
            }
            if (!EsEmbargoPendiente(datos))
            {
                throw new Exception((datos?.Mensaje ?? "La API no ha contestado al buscar el embargo de nómina pendiente.") + " No se ha contabilizado nada.");
            }

            string concepto = _espacios.Replace(datos!.Concepto.Trim(), " ");
            string documento = string.IsNullOrWhiteSpace(datos.Documento) ? DOCUMENTO_NOMINA : datos.Documento.Trim();
            return new ReglaContabilizacionResponse
            {
                Lineas = [CrearLinea(apunteBancario, banco, concepto[..Math.Min(50, concepto.Length)], documento[..Math.Min(10, documento.Length)])]
            };
        }

        #endregion

        /// <summary>EL núcleo: la 46500004 al Debe por el cargo, contra el banco, en _ConcBanco y ALG.</summary>
        private static PreContabilidadDTO CrearLinea(ApunteBancarioDTO apunteBancario, BancoDTO banco, string concepto, string documento)
        {
            var linea = BancosViewModel.CrearPrecontabilidadDefecto();
            linea.Diario = "_ConcBanco";
            linea.Cuenta = CUENTA_EMBARGOS;
            linea.Concepto = concepto;
            linea.Documento = documento;
            linea.Fecha = new DateOnly(apunteBancario.FechaOperacion.Year, apunteBancario.FechaOperacion.Month, apunteBancario.FechaOperacion.Day);
            linea.Delegacion = "ALG";
            linea.Debe = -apunteBancario.ImporteMovimiento;
            linea.Contrapartida = banco.CuentaContable;
            return linea;
        }

        public ReglaContabilizacionResponse ApuntesContabilizar(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad, BancoDTO banco)
        {
            if (_bancosService is not null && apuntesBancarios is not null && apuntesBancarios.Count() == 1 && EsCargoTributos(apuntesBancarios.First()))
            {
                return ApuntesFormatoNuevo(apuntesBancarios.First(), banco);
            }

            // Formato antiguo, como siempre
            if (apuntesBancarios is null || apuntesContabilidad is null || !apuntesBancarios.Any() || !apuntesContabilidad.Any())
            {
                return new ReglaContabilizacionResponse();
            }
            var apunteBancario = apuntesBancarios.First();

            var concepto = apunteBancario.RegistrosConcepto[1]?.ConceptoCompleto?.Trim() ?? string.Empty;
            concepto = $"Embargo {concepto}";

            // Obtener los últimos 10 caracteres
            string referenciaCompleta = apunteBancario.Referencia2.Trim();
            int longitud = referenciaCompleta.Length;
            int caracteresDeseados = 10;
            string ultimos10Caracteres;
            if (longitud >= caracteresDeseados)
            {
                ultimos10Caracteres = referenciaCompleta.Substring(longitud - caracteresDeseados);
            }
            else
            {
                // Manejar el caso donde la cadena es menor a 10 caracteres si es necesario
                ultimos10Caracteres = referenciaCompleta;
            }

            return new ReglaContabilizacionResponse
            {
                Lineas = [CrearLinea(apunteBancario, banco, FuncionesAuxiliaresReglas.FormatearConcepto(concepto), ultimos10Caracteres)]
            };
        }

        public bool EsContabilizable(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad)
        {
            if (EsFormatoAntiguo(apuntesBancarios, apuntesContabilidad))
            {
                return true;
            }

            // Formato nuevo: un único movimiento de banco (la línea sale solo de él); la contabilidad seleccionada no cuenta
            if (_bancosService is null || apuntesBancarios is null || apuntesBancarios.Count() != 1)
            {
                return false;
            }
            ApunteBancarioDTO apunteBancario = apuntesBancarios.First();
            return EsCargoTributos(apunteBancario) && EsEmbargoPendiente(Consultar(apunteBancario));
        }

        /// <summary>La transferencia al Juzgado con su expediente (hasta octubre de 2026). Sin cambios.</summary>
        private static bool EsFormatoAntiguo(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad)
        {
            if (apuntesBancarios is null || apuntesContabilidad is null || !apuntesBancarios.Any() || !apuntesContabilidad.Any())
            {
                return false;
            }
            var apunteBancario = apuntesBancarios.First();

            if (((apunteBancario.ConceptoComun == "99" &&
                apunteBancario.ConceptoPropio == "067") ||
                (apunteBancario.ConceptoComun == "04" &&
                apunteBancario.ConceptoPropio == "002")
                )
                &&
                apunteBancario.RegistrosConcepto != null &&
                apunteBancario.RegistrosConcepto.Count > 2 &&
                ((apunteBancario.RegistrosConcepto[2].Concepto?.ToUpper().Trim() == "3202-0000-05-0233-20") ||
                 (apunteBancario.RegistrosConcepto[2].Concepto?.ToUpper().Contains("EXP.2300000533") ?? false)))
            {
                return true;
            }

            return false;
        }
    }
}
