using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;

namespace Nesto.Modulos.PedidoCompra
{
    /// <summary>
    /// Quién ve el botón «Pedidos» de la pestaña Proveedores (y, por tanto, la entrada «Pedidos de compra» del panel lateral, que copia la
    /// visibilidad del grupo de la cinta). Carlos 10/12/26: Compras, Administración, Dirección e Informática; Almacén ya no.
    /// </summary>
    public static class PermisosPedidosCompra
    {
        /// <summary>
        /// Primero los grupos que el MenuBar ya ha consultado (y cacheado) al arrancar para los festivos; Compras al final, la única
        /// consulta nueva al dominio, una vez por sesión y solo para quien no está en los otros tres.
        /// </summary>
        public static bool PuedeVerPedidosCompra(IConfiguracion configuracion) =>
            configuracion != null &&
            (configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) ||
             configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) ||
             configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA) ||
             configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.COMPRAS));
    }
}
