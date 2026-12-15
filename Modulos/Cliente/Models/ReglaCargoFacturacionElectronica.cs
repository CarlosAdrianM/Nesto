using Nesto.Infrastructure.Shared;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// Sugerencia 1687 (OK de Carlos 15/12/26): al modificar un cliente, marcar «Facturación Electrónica» en una persona de contacto
    /// sustituye su cargo por el 22 (la API, GestorClientes al modificar, porque cada persona tiene un solo cargo) y al desmarcarla
    /// queda el de por defecto, no el que tenía. Antes de aceptarlo se pregunta si la persona YA EXISTE y tiene un cargo distinto del de
    /// por defecto y del 22. Personas nuevas (Numero 0) o sin cargo conocido (API que no lo manda): sin pregunta.
    /// </summary>
    public static class ReglaCargoFacturacionElectronica
    {
        public const string TITULO = "Facturación Electrónica";

        /// <summary>True si, al marcar la casilla, hay que preguntar antes porque la persona perdería su cargo.</summary>
        public static bool HayQuePreguntar(PersonaContactoDTO persona)
        {
            if (persona == null || persona.Numero == 0 || !persona.Cargo.HasValue)
            {
                return false;
            }
            short cargo = persona.Cargo.Value;
            return cargo != Constantes.Clientes.PersonasContacto.CARGO_POR_DEFECTO
                && cargo != Constantes.Clientes.PersonasContacto.CARGO_FACTURA_POR_CORREO;
        }

        public static string Mensaje(PersonaContactoDTO persona)
        {
            string quien = string.IsNullOrWhiteSpace(persona?.Nombre) ? "Esta persona" : persona.Nombre.Trim();
            string cargo = string.IsNullOrWhiteSpace(persona?.CargoDescripcion)
                ? "cargo " + persona?.Cargo
                : persona.CargoDescripcion.Trim();
            return $"{quien} tiene el cargo «{cargo}».\n\n"
                + "Cada persona de contacto tiene un solo cargo: si marca «Facturación Electrónica», al guardar perderá el cargo «" + cargo
                + "» y no lo recuperará aunque luego desmarque la casilla.\n\n"
                + "Si quiere conservarlo, añada otra persona de contacto para las facturas.\n\n"
                + "¿Quiere marcarla de todos modos?";
        }
    }
}
