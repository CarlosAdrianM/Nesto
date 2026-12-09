using Nesto.Modulos.Cajas.Interfaces;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Models.ReglasContabilizacion
{
    /// <summary>
    /// Carlos 09/12/26: el cargo de Meta Ads en el banco de PayPal («Pago con Pago de usuario de BillPay preaprobado
    /// paypal-ads-ireland1@fb.com Meta Platforms, Inc.») paga la factura de Meta (proveedor 1252) registrada desde su PDF
    /// (POST api/FacturasProveedor/Meta). La factura la busca la API: GET api/Bancos/PagoMetaPendiente (ese importe, ±5 días).
    ///
    /// EsContabilizable solo mira el texto (no llama a la API): así el botón se enciende aunque la factura todavía no esté
    /// registrada, y al pulsarlo se explica qué falta en vez de quedarse gris sin decir nada. La llamada a la API se hace en
    /// ApuntesContabilizar; si no hay factura, es dudosa o la API falla, lanza una excepción con el mensaje para el usuario
    /// (el ViewModel la enseña con ShowError) y no contabiliza nada.
    /// La línea es la misma que la de <see cref="ReglaPagoProveedor"/> (<see cref="ReglaPagoProveedor.CrearLineaPago"/>).
    /// </summary>
    internal class ReglaPagoMeta : IReglaContabilizacion
    {
        private static readonly CultureInfo _culturaEspanola = new("es-ES");
        private static readonly string[] _marcasMeta = ["paypal-ads-ireland1@fb.com", "metaplatforms"];

        private readonly IBancosService _bancosService;

        public ReglaPagoMeta(IBancosService bancosService)
        {
            _bancosService = bancosService;
        }

        public string Nombre => "Pago de publicidad de Meta";

        /// <summary>
        /// Un movimiento de PayPal (ConceptoPropio «PPA», el de los dos convertidores) que menciona a Meta en el concepto, sin
        /// importar mayúsculas ni cómo se haya partido el texto entre registros. Pura.
        /// </summary>
        internal static bool EsMovimientoMeta(ApunteBancarioDTO? apunte)
        {
            if (apunte?.RegistrosConcepto is null || apunte.ConceptoPropio?.Trim() != "PPA")
            {
                return false;
            }
            // El convertidor parte la descripción en trozos de 38 caracteres: se junta todo y se quitan los espacios
            string texto = string.Concat(apunte.RegistrosConcepto
                    .Where(r => r is not null)
                    .Select(r => (r.Concepto ?? string.Empty) + (r.Concepto2 ?? string.Empty)))
                .ToLowerInvariant();
            texto = string.Concat(texto.Where(c => !char.IsWhiteSpace(c)));
            return _marcasMeta.Any(texto.Contains);
        }

        /// <summary>El cargo (salida de dinero) de Meta, no la comisión de PayPal (ConceptoComun «17») ni un abono. Pura.</summary>
        internal static bool EsCargoMeta(ApunteBancarioDTO? apunte)
        {
            return apunte is not null
                && apunte.ClaveDebeOHaberMovimiento?.Trim() == "1"
                && apunte.ImporteMovimiento < 0
                && apunte.ConceptoComun?.Trim() != "17"
                && EsMovimientoMeta(apunte);
        }

        public bool EsContabilizable(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad)
        {
            // Un único movimiento de banco y ningún apunte de contabilidad: la línea sale solo del cargo
            if (apuntesBancarios is null || apuntesBancarios.Count() != 1 || (apuntesContabilidad is not null && apuntesContabilidad.Any()))
            {
                return false;
            }
            return EsCargoMeta(apuntesBancarios.First());
        }

        public ReglaContabilizacionResponse ApuntesContabilizar(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad, BancoDTO banco)
        {
            if (apuntesBancarios is null || apuntesBancarios.Count() != 1 || !EsCargoMeta(apuntesBancarios.First()))
            {
                return new ReglaContabilizacionResponse();
            }
            ApunteBancarioDTO apunteBancario = apuntesBancarios.First();

            PagoMetaPendienteDTO? pago;
            try
            {
                pago = Task.Run(async () => await _bancosService.LeerPagoMetaPendiente(
                    apunteBancario.ImporteMovimiento, apunteBancario.FechaOperacion.Date)).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                throw new Exception($"No se ha podido buscar la factura de Meta pendiente de pago: {ex.Message}\nNo se ha contabilizado nada.", ex);
            }

            ExtractoProveedorDTO pagoPendiente = ElegirFactura(pago, apunteBancario.ImporteMovimiento, apunteBancario.FechaOperacion);
            return new ReglaContabilizacionResponse
            {
                Lineas = [ReglaPagoProveedor.CrearLineaPago(pagoPendiente, apunteBancario, banco)]
            };
        }

        /// <summary>
        /// La factura que se paga, como el pago pendiente de <see cref="ReglaPagoProveedor"/>; si no hay una sola, una
        /// excepción con el mensaje para el usuario. Pura.
        /// </summary>
        internal static ExtractoProveedorDTO ElegirFactura(PagoMetaPendienteDTO? pago, decimal importe, DateTime fecha)
        {
            if (pago is null)
            {
                throw new Exception("La API no ha contestado al buscar la factura de Meta pendiente de pago. No se ha contabilizado nada.");
            }
            if (pago.Dudoso)
            {
                throw new Exception($"Hay varias facturas de Meta pendientes de ese importe ({ListaCandidatas(pago)}). Puntee a mano la que corresponda.");
            }
            if (!pago.Encontrada || pago.Factura is null)
            {
                throw new Exception($"No hay ninguna factura de Meta pendiente de {Math.Abs(importe).ToString("N2", _culturaEspanola)} € " +
                    $"cerca del {fecha.ToString("dd/MM/yyyy", _culturaEspanola)}. Registre primero la factura (subiendo su PDF) y vuelva a intentarlo.");
            }
            if (string.IsNullOrWhiteSpace(pago.Proveedor) || pago.Factura.NumeroOrden == 0)
            {
                throw new Exception("La API ha devuelto la factura de Meta sin proveedor o sin número de orden. No se ha contabilizado nada.");
            }
            FacturaMetaPendienteDTO factura = pago.Factura;
            return new ExtractoProveedorDTO
            {
                Id = factura.NumeroOrden,
                Empresa = pago.Empresa?.Trim(),
                Proveedor = pago.Proveedor.Trim(),
                Contacto = factura.Contacto?.Trim(),
                Documento = factura.Documento?.Trim(),
                DocumentoProveedor = factura.DocumentoProveedor?.Trim(),
                Delegacion = factura.Delegacion?.Trim(),
                FormaVenta = factura.FormaVenta?.Trim()
            };
        }

        /// <summary>Las igual de cercanas (las que impiden elegir); si la API no las manda, su mensaje.</summary>
        private static string ListaCandidatas(PagoMetaPendienteDTO pago)
        {
            List<FacturaMetaPendienteDTO> candidatas = pago.Candidatas ?? [];
            if (candidatas.Count == 0)
            {
                return pago.Mensaje?.Trim() ?? "la API no las detalla";
            }
            int menor = candidatas.Min(c => c.Dias);
            return string.Join(", ", candidatas
                .Where(c => c.Dias == menor)
                .Select(c => $"{(string.IsNullOrWhiteSpace(c.DocumentoProveedor) ? c.Documento?.Trim() : c.DocumentoProveedor.Trim())} " +
                    $"del {c.Fecha.ToString("dd/MM/yyyy", _culturaEspanola)}, nº orden {c.NumeroOrden}"));
        }
    }
}
