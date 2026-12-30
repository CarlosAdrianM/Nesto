using System.Collections.Generic;

namespace Nesto.Modulos.Cajas.Models.ReglasContabilizacion
{
    /// <summary>El proveedor que una regla ha encontrado para el apunte del banco, con la empresa en la que lo ha encontrado.</summary>
    internal sealed record ProveedorDeRegla(string Empresa, string Numero);

    /// <summary>
    /// Carlos 30/12/26: una regla que para encender el botón tiene que encontrar al proveedor lo dice, y el cuadre enseña su extracto sin
    /// volver a buscarlo. El proveedor va en la respuesta (no en la regla) porque puede haber dos evaluaciones a la vez.
    /// </summary>
    internal interface IReglaIdentificaProveedor : IReglaContabilizacion
    {
        bool EsContabilizable(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad, out ProveedorDeRegla? proveedorEncontrado);
    }
}
