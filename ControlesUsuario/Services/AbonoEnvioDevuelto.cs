using System;
using System.Collections.Generic;

namespace ControlesUsuario.Services
{
    // Circuito de devoluciones (NestoAPI, Carlos 02/12/26): los POCO de los endpoints nuevos de un envío devuelto, con los mismos
    // nombres que los DTO de NestoAPI (Infraestructure/Agencias/AbonoEnvioDevuelto.cs, AbonosEnvio.cs y CambioDecisionEnvio.cs).

    /// <summary>Una línea de lo que salió en el envío (LineaFacturaParaCopiarDTO de NestoAPI, la de GET …/CopiarFactura/Lineas).</summary>
    public class LineaFacturaAbonarEnvioModel
    {
        /// <summary>Todos los códigos de barras activos del producto (el principal, el primero). Vacía en portes y similares.</summary>
        public List<string> CodigosBarras { get; set; } = new List<string>();
        public int Pedido { get; set; }
        public int NumeroOrden { get; set; }
        public int? Albaran { get; set; }
        public DateTime? FechaAlbaran { get; set; }
        /// <summary>Portes, comisión… (cuenta contable): no se leen con la pistola, se ponen a mano si se abonan.</summary>
        public bool EsCuentaContable { get; set; }
        public bool EsGastosEnvio { get; set; }
        public string Producto { get; set; }
        public string Texto { get; set; }
        /// <summary>La cantidad facturada (negativa en una rectificativa).</summary>
        public decimal Cantidad { get; set; }
        /// <summary>Lo ya abonado antes.</summary>
        public decimal YaAbonada { get; set; }
        /// <summary>Lo que aún se puede abonar.</summary>
        public decimal QuedanPorAbonar { get; set; }
        public decimal Precio { get; set; }
        public decimal BaseImponible { get; set; }
        public decimal PorcentajeIVA { get; set; }
        public decimal ImporteIVA { get; set; }
        public decimal ImporteRE { get; set; }
    }

    /// <summary>Una factura de lo que salió en el envío, con sus líneas (FacturaParaAbonarEnvioDTO).</summary>
    public class FacturaAbonarEnvioModel
    {
        public string Empresa { get; set; }
        public string Factura { get; set; }
        public DateTime? FechaFactura { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public List<int> Albaranes { get; set; } = new List<int>();
        public List<LineaFacturaAbonarEnvioModel> Lineas { get; set; } = new List<LineaFacturaAbonarEnvioModel>();
    }

    /// <summary>GET api/EnviosAgencias/{id}/LineasParaAbonar (LineasParaAbonarEnvioDTO).</summary>
    public class LineasParaAbonarEnvioModel
    {
        public int Envio { get; set; }
        public string Empresa { get; set; }
        public int? Pedido { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        /// <summary>El destinatario del envío.</summary>
        public string Nombre { get; set; }
        public string Decision { get; set; }
        public bool HaVuelto { get; set; }
        public DateTime? FechaHaVuelto { get; set; }
        public bool AbonoHecho { get; set; }
        public List<string> FacturasAbono { get; set; } = new List<string>();
        /// <summary>«Pickings» (lo exacto del envío) o «Pedido» (sin dato: todo lo servido del pedido).</summary>
        public string Criterio { get; set; }
        public List<int> Pickings { get; set; } = new List<int>();
        public List<FacturaAbonarEnvioModel> Facturas { get; set; } = new List<FacturaAbonarEnvioModel>();
        public List<int> AlbaranesSinFacturar { get; set; } = new List<int>();
        public List<int> OtrosEnviosDelPedido { get; set; } = new List<int>();
        /// <summary>Queda algo por abonar.</summary>
        public bool Abonable { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string Mensaje { get; set; }
    }

    /// <summary>Una línea que se abona (LineaAbonarEnvioDTO): la de la factura y las unidades que han vuelto.</summary>
    public class LineaAbonarEnvioPeticion
    {
        public string Factura { get; set; }
        /// <summary>Solo si en esa factura el Nº Orden está en más de un pedido.</summary>
        public int? Pedido { get; set; }
        public int NumeroOrden { get; set; }
        public short Cantidad { get; set; }
        public bool NoVendible { get; set; }
    }

    /// <summary>POST api/EnviosAgencias/{id}/Abono (AbonarEnvioDTO).</summary>
    public class AbonarEnvioPeticion
    {
        public List<LineaAbonarEnvioPeticion> Lineas { get; set; } = new List<LineaAbonarEnvioPeticion>();
        /// <summary>True: la API dice lo que se abonaría sin escribir nada.</summary>
        public bool Ensayo { get; set; } = true;
        public string Motivo { get; set; }
        /// <summary>Abonar aunque no conste que la caja ha vuelto (solo Almacén y Dirección; deja rastro).</summary>
        public bool Forzar { get; set; }
    }

    /// <summary>Una línea de lo que se abona (o se abonaría), en positivo (LineaAbonoEnvioDTO).</summary>
    public class LineaAbonoEnvioModel
    {
        public string Factura { get; set; }
        public int Pedido { get; set; }
        public int NumeroOrden { get; set; }
        public string Producto { get; set; }
        public string Texto { get; set; }
        public decimal Cantidad { get; set; }
        public decimal Precio { get; set; }
        public decimal BaseImponible { get; set; }
        public decimal ImporteIVA { get; set; }
        public decimal ImporteRE { get; set; }
        public decimal Total { get; set; }
        public bool NoVendible { get; set; }
    }

    /// <summary>Una rectificativa del abono, una por factura abonada (AbonoFacturaEnvioDTO).</summary>
    public class AbonoFacturaEnvioModel
    {
        public string FacturaOriginal { get; set; }
        public bool Exitoso { get; set; }
        public int? PedidoAbono { get; set; }
        public string FacturaAbono { get; set; }
        public decimal Unidades { get; set; }
        public decimal BaseImponible { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>Cómo queda el abono de un envío (EstadoAbonoEnvioDTO): lo que devuelven AbonoHecho y NoProcedeAbonar.</summary>
    public class EstadoAbonoEnvioModel
    {
        public int Envio { get; set; }
        public string Decision { get; set; }
        public bool DecisionApuntada { get; set; }
        public bool AbonoHecho { get; set; }
        public bool AbonoNoProcede { get; set; }
        public List<string> FacturasAbono { get; set; } = new List<string>();
        public List<int> PedidosAbono { get; set; } = new List<int>();
        public DateTime? FechaAbono { get; set; }
        public string UsuarioAbono { get; set; }
        public bool AbonoParcial { get; set; }
        public string MotivoAbono { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>La respuesta de POST api/EnviosAgencias/{id}/Abono (AbonoEnvioResultadoDTO), importes en positivo.</summary>
    public class AbonoEnvioResultadoModel
    {
        public int Envio { get; set; }
        public bool Ensayo { get; set; }
        /// <summary>Estaba «SinDecidir»: se ha apuntado (o, en ensayo, se apuntaría) «Abonar».</summary>
        public bool DecisionApuntada { get; set; }
        public bool Forzado { get; set; }
        public List<LineaAbonoEnvioModel> Lineas { get; set; } = new List<LineaAbonoEnvioModel>();
        public decimal Unidades { get; set; }
        public decimal BaseImponible { get; set; }
        public decimal ImporteIVA { get; set; }
        public decimal ImporteRE { get; set; }
        public decimal Total { get; set; }
        /// <summary>Tras este abono queda algo de lo que salió en el envío sin abonar.</summary>
        public bool Parcial { get; set; }
        /// <summary>Las rectificativas hechas (vacía en ensayo).</summary>
        public List<AbonoFacturaEnvioModel> Abonos { get; set; } = new List<AbonoFacturaEnvioModel>();
        public EstadoAbonoEnvioModel Estado { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string Mensaje { get; set; }
    }

    /// <summary>POST api/EnviosAgencias/{id}/AbonoHecho (AbonoHechoEnvioDTO): se abonó por fuera del circuito.</summary>
    public class AbonoHechoEnvioPeticion
    {
        /// <summary>La factura rectificativa (obligatoria; tiene que existir).</summary>
        public string Factura { get; set; }
        public bool Parcial { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>
    /// POST api/EnviosAgencias/{id}/CambiarDecision (CambiarDecisionEnvioDTO): la decisión nueva y el motivo y, con «Reenviar», los datos
    /// de siempre del Reenviar (los de <see cref="ReenvioEnvioPeticion"/>).
    /// </summary>
    public class CambiarDecisionEnvioPeticion : ReenvioEnvioPeticion
    {
        /// <summary>«Abonar», «Reenviar» o «SinDecidir».</summary>
        public string Decision { get; set; }
        /// <summary>Obligatorio.</summary>
        public string Motivo { get; set; }
    }

    /// <summary>La respuesta de CambiarDecision (CambioDecisionEnvioDTO).</summary>
    public class CambioDecisionEnvioModel
    {
        public int Envio { get; set; }
        public int? Pedido { get; set; }
        public string DecisionAnterior { get; set; }
        public string Decision { get; set; }
        public bool SinCambios { get; set; }
        public int? EnvioNuevo { get; set; }
        public int? EnvioAnulado { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string Mensaje { get; set; }
    }

    /// <summary>Los códigos de error de los endpoints del circuito de devoluciones ({ Message, Codigo }; CodigosCircuitoDevoluciones).</summary>
    public static class CodigosCircuitoDevoluciones
    {
        public const string SIN_SCRIPT = "SIN_SCRIPT";
        public const string DECISION_REENVIAR = "DECISION_REENVIAR";
        public const string DECISION_FINAL = "DECISION_FINAL";
        public const string NO_ES_ABONAR = "NO_ES_ABONAR";
        public const string ABONO_HECHO = "ABONO_HECHO";
        public const string CAJA_NO_HA_VUELTO = "CAJA_NO_HA_VUELTO";
        public const string CAJA_YA_HA_VUELTO = "CAJA_YA_HA_VUELTO";
        public const string REENVIO_CON_ETIQUETA = "REENVIO_CON_ETIQUETA";
        public const string SIN_PEDIDO = "SIN_PEDIDO";
        public const string SIN_FACTURA = "SIN_FACTURA";
        public const string FACTURA_NO_EXISTE = "FACTURA_NO_EXISTE";
        public const string LINEAS_INVALIDAS = "LINEAS_INVALIDAS";
        public const string COPIA_FALLIDA = "COPIA_FALLIDA";
        public const string FORZAR_SIN_PERMISO = "FORZAR_SIN_PERMISO";
    }
}
