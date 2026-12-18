using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// «Pago de un efecto liquidado» (Carlos 11/12/26): un efecto del cliente que ya figura cobrado (un recibo girado en una remesa,
    /// u otro efecto ya liquidado) contra el que se puede apuntar un pago. Lo da GET api/Cobros/EfectosLiquidados?cliente=&amp;meses=.
    /// Qué se hace con el pago lo decide la API según la <see cref="Estrategia"/>.
    /// </summary>
    public class EfectoLiquidado
    {
        public const string ESTRATEGIA_RECIBO_GIRADO = "ReciboGirado";
        public const string ESTRATEGIA_DEFECTO = "Defecto";

        /// <summary>El nº de orden del efecto en el extracto (NumOrdenEfecto del POST).</summary>
        public int Id { get; set; }
        public string Empresa { get; set; }
        public string Contacto { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public decimal Importe { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? Vencimiento { get; set; }
        public string FormaPago { get; set; }
        /// <summary>El nº de la remesa en la que se giró (solo los recibos girados).</summary>
        public int? Remesa { get; set; }
        public DateTime? FechaGiro { get; set; }
        /// <summary>«ReciboGirado» o «Defecto».</summary>
        public string Estrategia { get; set; }
        /// <summary>Ya hay un impagado de ese documento y efecto: se cobra el impagado, no esto (409 EFECTO_YA_DEVUELTO).</summary>
        public bool YaDevuelto { get; set; }
        /// <summary>Ya tiene un cobro reservado vivo (409 COBRO_YA_RESERVADO).</summary>
        public bool ReservaViva { get; set; }
        /// <summary>3,00 € en un recibo girado sin devolver (lo que cobra el banco si lo devuelve); 0 en los demás.</summary>
        public decimal GastosPrevistos { get; set; }
        /// <summary>Solo en un recibo girado: el giro + N días laborables.</summary>
        public DateTime? FechaLimiteDevolucion { get; set; }

        public bool EsReciboGirado => string.Equals(Estrategia?.Trim(), ESTRATEGIA_RECIBO_GIRADO, StringComparison.OrdinalIgnoreCase);

        /// <summary>«Recibo girado» o «Otro efecto ya liquidado».</summary>
        public string TextoEstrategia => EsReciboGirado ? "Recibo girado" : "Otro efecto ya liquidado";

        /// <summary>Si ya ha venido devuelto o ya tiene un cobro reservado (vacío si no).</summary>
        public string TextoSituacion => YaDevuelto ? "Ya ha venido devuelto"
            : ReservaViva ? "Ya tiene un cobro reservado"
            : string.Empty;

        public string DocumentoEfecto => string.IsNullOrWhiteSpace(Efecto) ? Documento?.Trim() : $"{Documento?.Trim()}/{Efecto.Trim()}";

        /// <summary>Lo que se propone cobrar: el efecto más los gastos de devolución que se esperan.</summary>
        public decimal ImportePropuesto => Math.Round(Importe + GastosPrevistos, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>POST api/Cobros/EfectoLiquidado. <see cref="Clave"/>: la misma en el ensayo, la repetición con Confirmar y el real.</summary>
    public class CobroEfectoLiquidadoPeticion
    {
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public int NumOrdenEfecto { get; set; }
        public decimal Importe { get; set; }
        public DateTime FechaCobro { get; set; }
        /// <summary>EFC, TAR o TRN, según el botón de la forma de cobro.</summary>
        public string FormaPago { get; set; }
        /// <summary>La cuenta de cobro (57…). Vacía: la resuelve la API con los parámetros del usuario (CajaDefecto o CuentaBancoTarjeta).</summary>
        public string CuentaCobro { get; set; }
        /// <summary>El diario de la caja. Vacío: «_Caja» en Administración y Dirección, el DiarioCaja del usuario en los demás.</summary>
        public string Diario { get; set; }
        public string Delegacion { get; set; }
        public string FormaVenta { get; set; }
        public string ConceptoAdicional { get; set; }
        public Guid Clave { get; set; }
        public bool Confirmar { get; set; }
        public bool Ensayo { get; set; } = true;
    }

    /// <summary>Una línea del asiento que contabiliza (o contabilizaría, en el ensayo) la API. Los campos que no vengan, vacíos.</summary>
    public class LineaCobroEfectoLiquidado
    {
        public string Empresa { get; set; }
        public string TipoCuenta { get; set; }
        public string Cuenta { get; set; }
        public string Contacto { get; set; }
        public string Concepto { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public decimal Debe { get; set; }
        public decimal Haber { get; set; }
        public string Diario { get; set; }
        public string FormaPago { get; set; }
    }

    /// <summary>Respuesta de POST api/Cobros/EfectoLiquidado (ensayo o real).</summary>
    public class CobroEfectoLiquidadoRespuesta
    {
        public bool Ensayo { get; set; }
        public string Estrategia { get; set; }
        public string Concepto { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public decimal ImporteEfecto { get; set; }
        public decimal ImporteGastos { get; set; }
        public List<LineaCobroEfectoLiquidado> Lineas { get; set; } = [];
        public int? Asiento { get; set; }
        public int? NumOrdenCobro { get; set; }
        public int? ReservaId { get; set; }
        public DateTime? FechaLimiteAviso { get; set; }
        /// <summary>La clave ya estaba: es el cobro de antes, no se ha vuelto a contabilizar.</summary>
        public bool YaEstaba { get; set; }
        /// <summary>Solo en el enlace de pago (en Cajas siempre false: allí es un 409 EFECTO_YA_DEVUELTO).</summary>
        public bool YaDevuelto { get; set; }
        /// <summary>
        /// NestoAPI#937 (18/12/26): true si el cobro queda reservado a su recibo (recibo girado que puede venir devuelto), false si queda
        /// como saldo a favor del cliente, libre. null con una API anterior (entonces se deduce de la estrategia, como antes).
        /// </summary>
        public bool? Reservado { get; set; }
        /// <summary>NestoAPI#937: qué pasa con el cobro (reservado o saldo libre), de usted. Vacío con una API anterior.</summary>
        public string TextoReserva { get; set; }
        /// <summary>De usted, para enseñarlo tal cual.</summary>
        public string Mensaje { get; set; }

        public bool EsReciboGirado => string.Equals(Estrategia?.Trim(), EfectoLiquidado.ESTRATEGIA_RECIBO_GIRADO, StringComparison.OrdinalIgnoreCase);

        /// <summary>Si el cobro queda reservado: lo que diga la API y, con una API anterior, como antes (siempre reservado).</summary>
        public bool QuedaReservado => Reservado ?? true;
    }

    /// <summary>
    /// GET api/Cobros/Reservados (las columnas de dbo.CobrosReservados) y la respuesta de POST api/Cobros/Reservados/{id}/Liberar
    /// (la reserva; en el real, con Estado = «Liberado»). Estados: Reservado y Avisado (vivas), Liquidado, LiquidadoEnParte, Liberado.
    /// </summary>
    public class CobroReservado
    {
        public const string ESTADO_RESERVADO = "Reservado";
        public const string ESTADO_AVISADO = "Avisado";
        public const string ESTADO_LIQUIDADO = "Liquidado";
        public const string ESTADO_LIQUIDADO_EN_PARTE = "LiquidadoEnParte";
        public const string ESTADO_LIBERADO = "Liberado";

        public int Id { get; set; }
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public int NumOrdenCobro { get; set; }
        public int Asiento { get; set; }
        public int NumOrdenEfecto { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public int? Remesa { get; set; }
        public string Estrategia { get; set; }
        public decimal ImporteCobro { get; set; }
        public decimal ImporteEfecto { get; set; }
        public decimal ImporteGastos { get; set; }
        public DateTime? FechaCobro { get; set; }
        public DateTime? FechaGiro { get; set; }
        public DateTime? FechaLimiteAviso { get; set; }
        public string Estado { get; set; }
        public DateTime? FechaResolucion { get; set; }
        public int? NumOrdenImpagado { get; set; }
        public int? NumOrdenGastos { get; set; }
        public string Detalle { get; set; }
        public string Usuario { get; set; }
        public DateTime? Fecha { get; set; }

        public string DocumentoEfecto => string.IsNullOrWhiteSpace(Efecto) ? Documento?.Trim() : $"{Documento?.Trim()}/{Efecto.Trim()}";

        /// <summary>Reservado o Avisado: el cobro sigue apartado para su recibo (solo estas se pueden liberar).</summary>
        public bool EsViva => string.Equals(Estado?.Trim(), ESTADO_RESERVADO, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Estado?.Trim(), ESTADO_AVISADO, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Los textos de la pantalla (puros, de usted).</summary>
    public static class TextosEfectoLiquidado
    {
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        public const string TITULO = "Pago de un efecto liquidado";
        public const string NO_DISPONIBLE = "El pago de un efecto liquidado todavía no está disponible en el servidor. Se vuelve a la lista de deudas de siempre.";
        public const string NO_DISPONIBLE_ENLACE = "El enlace de pago de un efecto liquidado no está disponible ahora en el servidor. Se vuelve a la lista de deudas de siempre.";

        public static string Euros(decimal importe) => importe.ToString("C", Es);

        public static string Linea(LineaCobroEfectoLiquidado linea)
        {
            if (linea is null)
            {
                return string.Empty;
            }
            string cuenta = string.IsNullOrWhiteSpace(linea.Contacto) ? linea.Cuenta?.Trim() : $"{linea.Cuenta?.Trim()}/{linea.Contacto.Trim()}";
            string importe = linea.Debe != 0 ? $"Debe {Euros(linea.Debe)}" : $"Haber {Euros(linea.Haber)}";
            string empresa = string.IsNullOrWhiteSpace(linea.Empresa) ? string.Empty : $"[{linea.Empresa.Trim()}] ";
            return $"{empresa}{cuenta}: {linea.Concepto?.Trim()} — {importe}";
        }

        /// <summary>Lo que se va a contabilizar (respuesta del ensayo) y la pregunta.</summary>
        public static string ConfirmacionEnsayo(CobroEfectoLiquidadoRespuesta ensayo)
        {
            var partes = new List<string>
            {
                QueQuedaDelCobro(ensayo),
                $"Concepto: {ensayo.Concepto?.Trim()}"
            };
            if (ensayo.ImporteGastos != 0)
            {
                partes.Add($"Efecto: {Euros(ensayo.ImporteEfecto)} y gastos: {Euros(ensayo.ImporteGastos)}");
            }
            if (ensayo.Lineas?.Any() == true)
            {
                partes.Add("Se va a contabilizar:");
                partes.AddRange(ensayo.Lineas.Select(l => "  " + Linea(l)));
            }
            partes.Add(string.Empty);
            partes.Add("¿Quiere contabilizarlo?");
            return string.Join(Environment.NewLine, partes);
        }

        /// <summary>
        /// NestoAPI#937 (18/12/26): si el cobro queda reservado o libre, con el texto de la API (TextoReserva). Con una API anterior, el
        /// texto de antes según la estrategia.
        /// </summary>
        public static string QueQuedaDelCobro(CobroEfectoLiquidadoRespuesta respuesta)
        {
            if (!string.IsNullOrWhiteSpace(respuesta?.TextoReserva))
            {
                return respuesta.TextoReserva.Trim();
            }
            if (respuesta?.Reservado == false)
            {
                return "El cobro queda como saldo a favor del cliente, libre para descontar de otros efectos o pedidos.";
            }
            return respuesta?.EsReciboGirado == true
                ? "Recibo girado: el cobro se reserva hasta que llegue la devolución del banco."
                : "Otro efecto ya liquidado: el cobro se apunta contra él.";
        }

        /// <summary>El mensaje del cobro hecho: el asiento y, si es un recibo girado, hasta cuándo se espera la devolución.</summary>
        public static string Hecho(CobroEfectoLiquidadoRespuesta real)
        {
            if (real.YaEstaba && !string.IsNullOrWhiteSpace(real.Mensaje))
            {
                return real.Mensaje.Trim(); // «Este cobro ya estaba hecho (asiento …): no se ha vuelto a contabilizar.»
            }
            string texto = real.Asiento.HasValue ? $"Creado el asiento {real.Asiento.Value}." : "Cobro contabilizado.";
            if (!real.QuedaReservado)
            {
                // NestoAPI#937: no se reserva (no es un recibo girado): queda como saldo a favor del cliente
                return texto + " " + QueQuedaDelCobro(real);
            }
            if (real.EsReciboGirado)
            {
                texto += real.FechaLimiteAviso.HasValue
                    ? $" Se espera la devolución del recibo hasta el {real.FechaLimiteAviso.Value:dd/MM/yyyy}; si no llega, se avisará."
                    : " Se espera la devolución del recibo.";
            }
            return texto;
        }

        /// <summary>«¿Liberar el cobro reservado…?» con la reserva que devuelve el ensayo de la API (o la de la lista).</summary>
        public static string ConfirmacionLiberar(CobroReservado cobro, CobroReservado ensayo, string motivo = null)
        {
            CobroReservado r = ensayo ?? cobro;
            var partes = new List<string>
            {
                $"Cobro de {Euros(r.ImporteCobro)} del cliente {r.Cliente?.Trim()} reservado al recibo {r.DocumentoEfecto}" +
                    (r.Asiento != 0 ? $" (asiento {r.Asiento})." : "."),
                "Si lo libera, el cobro deja de estar reservado a ese recibo y pasa a ser saldo libre del cliente (Administración lo devuelve o lo aplica). No se contabiliza nada."
            };
            if (!string.IsNullOrWhiteSpace(motivo))
            {
                partes.Add($"Motivo: {motivo.Trim()}");
            }
            partes.AddRange(new[]
            {
                string.Empty,
                "¿Quiere liberarlo?"
            });
            return string.Join(Environment.NewLine, partes);
        }

        /// <summary>Lo que se dice tras liberar.</summary>
        public static string Liberado(CobroReservado cobro, CobroReservado real)
        {
            CobroReservado r = real ?? cobro;
            string estado = string.IsNullOrWhiteSpace(r.Estado) ? CobroReservado.ESTADO_LIBERADO : r.Estado.Trim();
            return $"Liberado el cobro reservado al recibo {r.DocumentoEfecto} (estado: {estado}). Ahora es saldo libre del cliente.";
        }

        /// <summary>
        /// Carlos 11/12/26: la pregunta del 409 confirmable al crear el enlace de pago de un efecto liquidado (COBRO_IMPORTE_NO_CUADRA por
        /// encima del recibo más los gastos previstos), con las cifras del desglose de la API; sin ellas, el mensaje de la API.
        /// </summary>
        public static string PreguntaImporteEnlace(Services.CobrosApiException ex)
        {
            if (ex is null)
            {
                return string.Empty;
            }
            string texto;
            if (ex.ImportePedido.HasValue && ex.ImporteRecibo.HasValue)
            {
                decimal gastos = ex.GastosPrevistos ?? 0;
                decimal maximo = ex.Maximo ?? ex.ImporteRecibo.Value + gastos;
                texto = $"El importe {Euros(ex.ImportePedido.Value)} supera al recibo ({Euros(ex.ImporteRecibo.Value)}) más los gastos previstos " +
                    $"({Euros(gastos)}), que suman {Euros(maximo)}.";
            }
            else
            {
                texto = ex.Message;
            }
            return texto + Environment.NewLine + Environment.NewLine + "¿Crear el enlace igualmente?";
        }

        /// <summary>
        /// El mensaje de un error al crear el enlace de pago de un efecto liquidado: el de la API y, si el recibo ya se ha devuelto, qué
        /// hacer (el enlace tiene que ser del impagado).
        /// </summary>
        public static string ErrorEnlace(Services.CobrosApiException ex)
        {
            if (ex is null)
            {
                return string.Empty;
            }
            if (ex.NoDisponible)
            {
                string detalle = string.IsNullOrWhiteSpace(ex.Message) || ex.Message.Contains("(error ") ? string.Empty : Environment.NewLine + Environment.NewLine + ex.Message;
                return NO_DISPONIBLE_ENLACE + detalle;
            }
            if (ex.Codigo == Services.CobrosApiException.EFECTO_YA_DEVUELTO)
            {
                return ex.Message + Environment.NewLine + Environment.NewLine +
                    "Para el enlace, desmarque «Pago de un efecto liquidado» y marque el impagado (y sus gastos) en la lista de deudas.";
            }
            return ex.Message;
        }
    }
}
