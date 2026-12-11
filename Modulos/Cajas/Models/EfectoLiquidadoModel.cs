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
        public string Remesa { get; set; }
        public DateTime? FechaGiro { get; set; }
        public string Estrategia { get; set; }
        public bool YaDevuelto { get; set; }
        public bool ReservaViva { get; set; }
        public decimal GastosPrevistos { get; set; }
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
        public string FormaPago { get; set; }
        public string CuentaCobro { get; set; }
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

        public bool EsReciboGirado => string.Equals(Estrategia?.Trim(), EfectoLiquidado.ESTRATEGIA_RECIBO_GIRADO, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>GET api/Cobros/Reservados: un cobro apuntado contra un recibo girado que se espera devuelto.</summary>
    public class CobroReservado
    {
        public int Id { get; set; }
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public decimal ImporteCobro { get; set; }
        public decimal ImporteEfecto { get; set; }
        public decimal ImporteGastos { get; set; }
        public DateTime? FechaCobro { get; set; }
        public DateTime? FechaGiro { get; set; }
        public DateTime? FechaLimiteAviso { get; set; }
        public string Estado { get; set; }
        public string Estrategia { get; set; }
        public string Detalle { get; set; }

        public string DocumentoEfecto => string.IsNullOrWhiteSpace(Efecto) ? Documento?.Trim() : $"{Documento?.Trim()}/{Efecto.Trim()}";
    }

    /// <summary>Respuesta de POST api/Cobros/Reservados/{id}/Liberar. La API puede mandar más; se lee lo que se conoce.</summary>
    public class ResultadoLiberarCobroReservado
    {
        public bool Ensayo { get; set; }
        public string Mensaje { get; set; }
        public string Concepto { get; set; }
        public int? Asiento { get; set; }
        public List<LineaCobroEfectoLiquidado> Lineas { get; set; } = [];
    }

    /// <summary>Los textos de la pantalla (puros, de usted).</summary>
    public static class TextosEfectoLiquidado
    {
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        public const string TITULO = "Pago de un efecto liquidado";
        public const string NO_DISPONIBLE = "El pago de un efecto liquidado todavía no está disponible en el servidor. Se vuelve a la lista de deudas de siempre.";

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
                ensayo.EsReciboGirado
                    ? "Recibo girado: el cobro se reserva hasta que llegue la devolución del banco."
                    : "Otro efecto ya liquidado: el cobro se apunta contra él.",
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

        /// <summary>El mensaje del cobro hecho: el asiento y, si es un recibo girado, hasta cuándo se espera la devolución.</summary>
        public static string Hecho(CobroEfectoLiquidadoRespuesta real)
        {
            string texto = real.Asiento.HasValue ? $"Creado el asiento {real.Asiento.Value}." : "Cobro contabilizado.";
            if (real.EsReciboGirado)
            {
                texto += real.FechaLimiteAviso.HasValue
                    ? $" Se espera la devolución del recibo hasta el {real.FechaLimiteAviso.Value:dd/MM/yyyy}; si no llega, se avisará."
                    : " Se espera la devolución del recibo.";
            }
            return texto;
        }

        /// <summary>«¿Liberar el cobro reservado…?» con lo que diga el ensayo de la API.</summary>
        public static string ConfirmacionLiberar(CobroReservado cobro, ResultadoLiberarCobroReservado ensayo)
        {
            var partes = new List<string>
            {
                $"Cobro reservado al recibo {cobro.DocumentoEfecto} del cliente {cobro.Cliente?.Trim()} ({Euros(cobro.ImporteCobro)})."
            };
            if (!string.IsNullOrWhiteSpace(ensayo?.Mensaje))
            {
                partes.Add(ensayo.Mensaje.Trim());
            }
            if (ensayo?.Lineas?.Any() == true)
            {
                partes.Add("Se va a contabilizar:");
                partes.AddRange(ensayo.Lineas.Select(l => "  " + Linea(l)));
            }
            partes.Add(string.Empty);
            partes.Add("¿Quiere liberarlo?");
            return string.Join(Environment.NewLine, partes);
        }
    }
}
