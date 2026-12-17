using Nesto.Infrastructure.Shared;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Incidencia 1710 (Aida, 17/12/26): a qué empresa va lo que sobra de un cobro de Cajas (la línea «A CUENTA»).
    /// Se cobraban 15,00 € de una factura de la empresa 3 de 14,15 € y los 0,85 € que sobraban iban a la empresa 1.
    ///
    /// La regla, en este orden:
    /// 1. Si se ha cambiado la empresa a mano con el atajo (EmpresaTraspaso distinta de la de por defecto), manda esa.
    /// 2. Si todas las deudas elegidas son de una misma empresa, lo que sobra va a esa empresa.
    /// 3. Si hay deudas de varias empresas o ninguna, como siempre: EmpresaTraspaso.
    ///
    /// Devuelve la empresa sin relleno («3», no «3  »), para que vaya en la misma contrapartida que las deudas de esa
    /// empresa (Nesto#561).
    /// </summary>
    public static class ReglaEmpresaACuentaCobro
    {
        public static string Empresa(string empresaTraspaso, IEnumerable<string> empresasDeudas)
        {
            string traspaso = empresaTraspaso?.Trim();
            if (traspaso != Constantes.Empresas.EMPRESA_DEFECTO.Trim())
            {
                return traspaso;
            }

            List<string> empresas = (empresasDeudas ?? Enumerable.Empty<string>())
                .Select(e => e?.Trim())
                .Distinct()
                .ToList();
            if (empresas.Count == 1 && !string.IsNullOrEmpty(empresas[0]))
            {
                return empresas[0];
            }
            return traspaso;
        }
    }
}
