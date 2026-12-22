using Nesto.Modulos.Cajas.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nesto.Modulos.Cajas.Models.ReglasContabilizacion
{
    /// <summary>
    /// Carlos 22/12/26: el recibo anual de Mapfre Vida del seguro de accidentes del convenio colectivo (póliza 0551880235124,
    /// «ACCIDENTES COLECTIVOS», cargo de 325,73 € del 01/12/26). Como en 2022, 2023 y 2025: 62500000, ALG / ADM / CA, y el
    /// documento es el número del recibo. Solo este seguro: otros recibos de Mapfre no los reconoce.
    /// </summary>
    internal class ReglaSeguroAccidentesMapfre : IReglaContabilizacion
    {
        internal const string CUENTA = "62500000";
        internal const string CONCEPTO = "Mapfre convenio colectivo accidentes anual";
        internal const string POLIZA = "0551880235124";

        public string Nombre => "Seguro de accidentes del convenio (Mapfre)";

        private static string Texto(ApunteBancarioDTO apunte) =>
            string.Concat((apunte?.RegistrosConcepto ?? []).Where(r => r != null).Select(r => r.ConceptoCompleto ?? string.Empty));

        public ReglaContabilizacionResponse ApuntesContabilizar(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad, BancoDTO banco)
        {
            if (apuntesBancarios is null || !apuntesBancarios.Any())
            {
                return new ReglaContabilizacionResponse();
            }
            ApunteBancarioDTO apunteBancario = apuntesBancarios.First();

            PreContabilidadDTO linea = BancosViewModel.CrearPrecontabilidadDefecto();
            linea.Diario = "_ConcBanco";
            linea.Cuenta = CUENTA;
            linea.Concepto = CONCEPTO;
            Match recibo = Regex.Match(Texto(apunteBancario), @"RECIBO\s*:\s*(\d+)", RegexOptions.IgnoreCase);
            linea.Documento = FuncionesAuxiliaresReglas.UltimosDiezCaracteres(recibo.Success ? recibo.Groups[1].Value : apunteBancario.Referencia2 ?? string.Empty);
            linea.Fecha = new DateOnly(apunteBancario.FechaOperacion.Year, apunteBancario.FechaOperacion.Month, apunteBancario.FechaOperacion.Day);
            linea.Delegacion = "ALG";
            linea.Departamento = "ADM";
            linea.CentroCoste = "CA";
            linea.Debe = -apunteBancario.ImporteMovimiento;
            linea.Contrapartida = banco.CuentaContable;
            return new ReglaContabilizacionResponse { Lineas = [linea] };
        }

        public bool EsContabilizable(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad)
        {
            if (apuntesBancarios is null || !apuntesBancarios.Any())
            {
                return false;
            }
            ApunteBancarioDTO apunte = apuntesBancarios.First();
            if (apunte.ConceptoComun != "03" || apunte.ConceptoPropio != "035" || apunte.ImporteMovimiento >= 0)
            {
                return false;
            }
            string texto = Texto(apunte);
            return texto.Contains("MAPFRE VIDA", StringComparison.OrdinalIgnoreCase) &&
                (texto.Contains(POLIZA, StringComparison.OrdinalIgnoreCase) || texto.Contains("ACCIDENTES COLECTIVOS", StringComparison.OrdinalIgnoreCase));
        }
    }
}
