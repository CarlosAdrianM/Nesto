using System;
using System.Collections.Generic;

namespace Nesto.Modulos.OfertasCombinadas.Models
{
    public class OfertaCombinadaModel
    {
        public int Id { get; set; }
        public string Empresa { get; set; }
        public string Nombre { get; set; }
        public decimal ImporteMinimo { get; set; }
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        // NestoAPI#290: la unidad a base 0 debe ser la de menor tarifa del conjunto y las pagadas
        // cubren su tarifa (suelo dinámico). Por defecto true en las ofertas nuevas.
        public bool RegalarMenorImporte { get; set; }
        // NestoAPI#292: unidades gratis por instancia de la oferta (3+2 → 2). Default 1.
        public short UnidadesRegaladas { get; set; } = 1;
        public string Usuario { get; set; }
        public DateTime FechaModificacion { get; set; }
        public List<OfertaCombinadaDetalleModel> Detalles { get; set; }
    }

    public class OfertaCombinadaDetalleModel
    {
        public int Id { get; set; }
        public string Producto { get; set; }
        public string ProductoNombre { get; set; }
        // NestoAPI#282: fila de FILTRO (Producto null): casa las líneas del pedido por familia
        // y/o prefijo del nombre del producto; la cantidad se cuenta agregada entre todas.
        public string Familia { get; set; }
        public string FiltroProducto { get; set; }
        // NestoAPI#289: el filtro también puede casar por Grupo y/o Subgrupo del producto
        // (todos los criterios informados en AND). En blanco = igual que antes.
        public string Grupo { get; set; }
        public string Subgrupo { get; set; }
        public short Cantidad { get; set; }
        public decimal Precio { get; set; }
        // Líneas con el mismo GrupoAlternativa son intercambiables ("elige 1"); null = obligatoria.
        public int? GrupoAlternativa { get; set; }
        // Si true, Cantidad es un MÁXIMO: el pedido puede llevar de 0 a Cantidad sin que la oferta
        // deje de validar (extra opcional, p. ej. folletos/expositor). NestoAPI#239.
        public bool PermitirCantidadMenor { get; set; }
    }

    public class OfertaCombinadaCreateModel
    {
        public string Empresa { get; set; }
        public string Nombre { get; set; }
        public decimal ImporteMinimo { get; set; }
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        // NestoAPI#290: por defecto true (las ofertas nuevas nacen con la regla activada).
        public bool RegalarMenorImporte { get; set; } = true;
        // NestoAPI#292: unidades gratis por instancia (3+2 → 2). Default 1.
        public short UnidadesRegaladas { get; set; } = 1;
        public List<OfertaCombinadaDetalleCreateModel> Detalles { get; set; }
    }

    public class OfertaCombinadaDetalleCreateModel
    {
        public int Id { get; set; }
        public string Producto { get; set; }
        // NestoAPI#282: fila de FILTRO (Producto null): familia y/o prefijo del nombre.
        public string Familia { get; set; }
        public string FiltroProducto { get; set; }
        // NestoAPI#289: filtro por Grupo y/o Subgrupo del producto (AND con familia/prefijo).
        public string Grupo { get; set; }
        public string Subgrupo { get; set; }
        public short Cantidad { get; set; }
        public decimal Precio { get; set; }
        public int? GrupoAlternativa { get; set; }
        public bool PermitirCantidadMenor { get; set; }
    }

    // NestoAPI#289: item del combo de subgrupos del detalle (GET api/Productos/Subgrupos, ya
    // ordenado por grupo + descripción). La opción en blanco (Grupo/Subgrupo vacíos) deja la
    // fila sin filtro de subgrupo, exactamente igual que antes de la #289.
    public class SubgrupoComboModel
    {
        public string Grupo { get; set; }
        public string Subgrupo { get; set; }
        public string Nombre { get; set; }
        // Clave estable para SelectedValue: con separador porque el grupo puede tener menos de 3 letras.
        public string Clave => $"{Grupo}|{Subgrupo}";
        public string Etiqueta => string.IsNullOrEmpty(Subgrupo) ? Nombre : $"{Grupo}/{Subgrupo} - {Nombre}";
    }

    public class OfertaPermitidaFamiliaModel
    {
        public int NOrden { get; set; }
        public string Empresa { get; set; }
        public string Familia { get; set; }
        public string FamiliaDescripcion { get; set; }
        public short CantidadConPrecio { get; set; }
        public short CantidadRegalo { get; set; }
        public string FiltroProducto { get; set; }
        // NestoAPI#564: subgrupo al que se limita la regla (null = toda la familia) y si PROHÍBE la oferta.
        public string SubGrupo { get; set; }
        public bool Denegar { get; set; }
        // Sugerencia 643: caducidad. Nulas = sin límite por ese lado (sin FechaHasta = permanente).
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        /// <summary>Lo calcula el servidor: si la oferta está en vigor hoy. Por defecto true: una API
        /// anterior a la sugerencia 643 no lo manda y sus ofertas no tienen fechas.</summary>
        public bool Vigente { get; set; } = true;
        /// <summary>«Para quién»: 1 solo profesionales, 2 profesionales y público, null sin elegir (como en OfertaProductoModel).</summary>
        public byte? Destinatarios { get; set; }
        /// <summary>«En la web». La API nueva lo manda siempre; null = una API anterior que no lo conoce.</summary>
        public bool? EnLaWeb { get; set; }
        public string Usuario { get; set; }
        public DateTime FechaModificacion { get; set; }
    }

    public class OfertaPermitidaFamiliaCreateModel
    {
        public string Empresa { get; set; }
        public string Familia { get; set; }
        public short CantidadConPrecio { get; set; }
        public short CantidadRegalo { get; set; }
        public string FiltroProducto { get; set; }
        // NestoAPI#564: se mandan SIEMPRE. En el PUT la API conserva lo que haya si llegan a null
        // (para los Nesto antiguos), así que "sin subgrupo" viaja como "" y no como null.
        public string SubGrupo { get; set; }
        public bool Denegar { get; set; }
        // Sugerencia 643: las fechas viajan siempre, con ActualizarFechas = true. Sin esa marca
        // (Nesto antiguo) la API conserva las que tenga la fila en el PUT.
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public bool ActualizarFechas { get; set; } = true;
        // «Para quién» y «En la web» (16/12/26): null = no tocar y no se mandan; Destinatarios 0 = quitarlo.
        // Nunca se manda Audiencia: la calcula la API.
        public byte? Destinatarios { get; set; }
        public bool? EnLaWeb { get; set; }
        public bool ShouldSerializeDestinatarios() => Destinatarios.HasValue;
        public bool ShouldSerializeEnLaWeb() => EnLaWeb.HasValue;
    }

    /// <summary>NestoAPI#233: lo que se ha mandado a los vendedores de NestoApp y a cuántos dispositivos ha llegado.</summary>
    public class ResultadoInformarVendedoresModel
    {
        public string Titulo { get; set; }
        public string Cuerpo { get; set; }
        public string Ruta { get; set; }
        public int DispositivosNotificados { get; set; }
    }
}
