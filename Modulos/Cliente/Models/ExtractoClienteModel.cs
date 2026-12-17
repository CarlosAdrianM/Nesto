using System;
using System.ComponentModel;

namespace Nesto.Modulos.Cliente.Models
{
    /// <summary>
    /// Nesto#419: movimiento del extracto de cliente (ExtractoClienteDTO de NestoAPI, que ya
    /// viene con nombres en camelCase — Newtonsoft es case-insensitive). Seleccionado es
    /// estado de UI (checkbox del grid para elegir los dos movimientos a liquidar) y notifica
    /// para que el ViewModel refresque el CanExecute de Liquidar.
    /// </summary>
    public class ExtractoClienteModel : INotifyPropertyChanged
    {
        public int Id { get; set; }
        public string Empresa { get; set; }
        public int Asiento { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public DateTime Fecha { get; set; }
        public string Tipo { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public string Concepto { get; set; }
        public decimal Importe { get; set; }
        public decimal ImportePendiente { get; set; }
        public string Vendedor { get; set; }
        public DateTime? Vencimiento { get; set; }
        public string Ccc { get; set; }
        public string Ruta { get; set; }
        public string Estado { get; set; }
        public string FormaPago { get; set; }
        /// <summary>Nesto#478 / NestoAPI#492: el nº de documento es una factura existente; se puede abrir desde la fila.</summary>
        public bool TieneFactura { get; set; }

        private SenalEventoModel _senal;
        /// <summary>NestoAPI#591: si este apunte a favor es la señal de un evento (estado de UI, viene de api/Eventos/Senales/Cliente).</summary>
        public SenalEventoModel Senal
        {
            get => _senal;
            set
            {
                if (_senal != value)
                {
                    _senal = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Senal)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SenalTexto)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EsSenal)));
                }
            }
        }

        public bool EsSenal => Senal != null;

        /// <summary>«Señal: Masterclass Cloasma 13/10» o vacío.</summary>
        public string SenalTexto => Senal?.TextoExtracto;

        private bool _seleccionado;
        public bool Seleccionado
        {
            get => _seleccionado;
            set
            {
                // NestoAPI#876: un movimiento de otra ficha equivalente no se marca para liquidar; sugerencia 1714: uno liquidado tampoco
                bool nuevo = value && !EsDeOtraFicha && !EsLiquidado;
                if (_seleccionado != nuevo)
                {
                    _seleccionado = nuevo;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Seleccionado)));
                }
            }
        }

        private bool _esDeOtraFicha;
        /// <summary>
        /// NestoAPI#876 (27/11/26, estado de UI): con «Incluir fichas equivalentes», el movimiento es de otra ficha (su número en
        /// <see cref="Cliente"/>): solo se consulta; ni se liquida ni se marca como señal desde aquí.
        /// </summary>
        public bool EsDeOtraFicha
        {
            get => _esDeOtraFicha;
            set
            {
                if (_esDeOtraFicha != value)
                {
                    _esDeOtraFicha = value;
                    if (value)
                    {
                        Seleccionado = false;
                    }
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EsDeOtraFicha)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SePuedeTocar)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MotivoSoloLectura)));
                }
            }
        }

        public bool SePuedeTocar => !EsDeOtraFicha && !EsLiquidado;

        /// <summary>
        /// Sugerencia 1714 (17/12/26): movimiento ya liquidado (pendiente 0), que solo llega con «Ver también los liquidados». Se ve en gris,
        /// no suma en el total pendiente y no se marca para liquidar ni como señal: solo se consulta o se desliquida (fila seleccionada).
        /// </summary>
        public bool EsLiquidado => ImportePendiente == 0;

        public const string MOTIVO_LIQUIDADO = "Movimiento liquidado: solo para consultar o para deshacer su liquidación con «Desliquidar». No se puede liquidar ni marcar como señal.";

        /// <summary>Por qué la fila no se puede tocar (null si se puede).</summary>
        public string MotivoSoloLectura => EsDeOtraFicha ? ReglasPantallaEquivalentes.MOTIVO_SOLO_LECTURA : EsLiquidado ? MOTIVO_LIQUIDADO : null;

        public event PropertyChangedEventHandler PropertyChanged;
    }

    /// <summary>Sugerencia 1714: una liquidación del movimiento (LiquidacionDeshacerDTO de POST api/ExtractosCliente/Desliquidar).</summary>
    public class LiquidacionDeshacerModel
    {
        public int Movimiento { get; set; }
        public int Con { get; set; }
        public string DocumentoCon { get; set; }
        public string ConceptoCon { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Importe { get; set; }
        public decimal PendienteMovimientoAntes { get; set; }
        public decimal PendienteMovimientoDespues { get; set; }
        public decimal? PendienteConAntes { get; set; }
        public decimal? PendienteConDespues { get; set; }
        public int? Asiento { get; set; }
        public int ApuntesAsiento { get; set; }
        public decimal ImporteAsiento { get; set; }
        public bool SePuede { get; set; }
        public string Motivo { get; set; }
        public string Resumen { get; set; }

        /// <summary>«Con el 123 (NV2620046) del 14/12/2026: 85,56 €».</summary>
        public string Texto => $"Con el {Con}{(string.IsNullOrWhiteSpace(DocumentoCon) ? string.Empty : $" ({DocumentoCon.Trim()})")} " +
            $"del {Fecha:dd/MM/yyyy}: {Importe:C}";
    }

    /// <summary>Sugerencia 1714: respuesta de POST api/ExtractosCliente/Desliquidar (ensayo o de verdad).</summary>
    public class ResultadoDesliquidarModel
    {
        public bool Ensayo { get; set; }
        public string Empresa { get; set; }
        public int Movimiento { get; set; }
        public string Documento { get; set; }
        public decimal ImportePendiente { get; set; }
        public System.Collections.Generic.List<LiquidacionDeshacerModel> Liquidaciones { get; set; } = new System.Collections.Generic.List<LiquidacionDeshacerModel>();
        public int? Elegida { get; set; }
        public bool HayQueElegir { get; set; }
        public bool Hecho { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>Respuesta del POST ExtractosCliente/Liquidar (NestoAPI#333).</summary>
    public class ResultadoLiquidacionModel
    {
        public bool Exito { get; set; }
        public decimal ImportePdteOrigen { get; set; }
        public decimal ImportePdteDestino { get; set; }
    }
}
