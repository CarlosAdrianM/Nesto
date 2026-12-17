using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;

namespace ControlesUsuario.Dialogs
{
    /// <summary>Una línea del envío perdido en el diálogo: la cantidad se puede bajar (por defecto, todo lo que salió).</summary>
    public class LineaPerdidoEditable : ObservableObject
    {
        private int _cantidad;

        public LineaPerdidoEditable(LineaEnvioPerdidoModel linea, bool veCoste = false)
        {
            VeCoste = veCoste;
            NumeroOrden = linea.NumeroOrden;
            Producto = linea.Producto?.Trim();
            Texto = linea.Texto?.Trim();
            CantidadOriginal = linea.Cantidad;
            _cantidad = linea.Cantidad;
            Coste = linea.Coste;
            Disponible = linea.Disponible;
        }

        public int NumeroOrden { get; }
        public string Producto { get; }
        public string Texto { get; }
        public int CantidadOriginal { get; }
        public decimal? Coste { get; }
        public decimal? Disponible { get; }

        public bool VeCoste { get; }

        /// <summary>Vacío si no se puede ver el coste (ni «0,00 €»).</summary>
        public string TextoCoste => VeCoste ? FormatoPerdidos.Importe(Coste) : string.Empty;

        /// <summary>Entre 0 y lo que salió en el envío.</summary>
        public int Cantidad
        {
            get => _cantidad;
            set
            {
                int valor = value < 0 ? 0 : value > CantidadOriginal ? CantidadOriginal : value;
                if (SetProperty(ref _cantidad, valor))
                {
                    OnPropertyChanged(nameof(SinStockSuficiente));
                }
                else if (valor != value)
                {
                    OnPropertyChanged(); // vuelve a pintar el valor corregido
                }
            }
        }

        /// <summary>No hay disponible para reponer la cantidad elegida (solo aviso: lo decide la API).</summary>
        public bool SinStockSuficiente => Disponible.HasValue && Cantidad > 0 && Disponible.Value < Cantidad;
    }

    /// <summary>
    /// «Perdido por la agencia…» (encargo de Carlos, 17/12/26): dice en claro qué va a pasar con el envío perdido (qué productos, la cuenta
    /// de gasto de la agencia, qué recibo se retiene y los avisos; el coste solo a quien la API diga <c>VeCoste</c>) y deja elegir «Volver a mandárselo» (por defecto)
    /// o «El cliente ya no lo quiere: abonárselo», las cantidades y el motivo. Devuelve OK con <see cref="PARAMETRO_PETICION"/>
    /// (<see cref="RegistrarPerdidoPeticion"/>, con Ensayo = true: quien llama ensaya y luego lo hace de verdad).
    /// </summary>
    public class PerdidoAgenciaDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "PerdidoAgenciaDialog";
        public const string PARAMETRO_PROPUESTA = "propuesta";
        public const string PARAMETRO_PETICION = "peticion";
        public const int LONGITUD_MAXIMA_MOTIVO = 255;

        public const string TEXTO_FACTURA_NO_SE_TOCA = "La factura del cliente no se toca: él no verá abonos ni cargos por esto.";

        private EnvioPerdidoPropuestaModel _propuesta = new EnvioPerdidoPropuestaModel();
        private string _solucion = RegistrarPerdidoPeticion.REPONER;
        private string _motivo;
        private bool _retenerRecibo = true;

        public PerdidoAgenciaDialogViewModel()
        {
            Title = GestorEnviosPerdidos.TITULO_PERDIDO;
            Lineas = new ObservableCollection<LineaPerdidoEditable>();
            AceptarCommand = new RelayCommand(Aceptar, () => PuedeAceptar);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        public ObservableCollection<LineaPerdidoEditable> Lineas { get; }

        public string Cabecera
        {
            get
            {
                EnvioPerdidoPropuestaModel p = _propuesta;
                var partes = new List<string> { $"Envío {p.Envio}" };
                if (p.Pedido.HasValue)
                {
                    partes.Add($"pedido {p.Pedido}");
                }
                string cliente = string.Join("/", new[] { p.Cliente?.Trim(), p.Contacto?.Trim() }.Where(t => !string.IsNullOrEmpty(t)));
                string nombre = p.Nombre?.Trim();
                if (!string.IsNullOrEmpty(nombre) || !string.IsNullOrEmpty(cliente))
                {
                    partes.Add(string.IsNullOrEmpty(cliente) ? nombre : string.IsNullOrEmpty(nombre) ? $"cliente {cliente}" : $"{nombre} ({cliente})");
                }
                return string.Join(" · ", partes);
            }
        }

        /// <summary>«GLS ha perdido este envío.»</summary>
        public string Subtitulo
        {
            get
            {
                string agencia = !string.IsNullOrWhiteSpace(_propuesta.NombreAgencia) ? _propuesta.NombreAgencia.Trim()
                    : !string.IsNullOrWhiteSpace(_propuesta.AgenciaPerdio) ? _propuesta.AgenciaPerdio.Trim() : "La agencia";
                return $"{agencia} ha perdido este envío. Elija qué se hace con el cliente:";
            }
        }

        public string Solucion
        {
            get => _solucion;
            set
            {
                if (SetProperty(ref _solucion, value))
                {
                    OnPropertyChanged(nameof(EsReponer));
                    OnPropertyChanged(nameof(EsAbonar));
                    OnPropertyChanged(nameof(QueVaAPasar));
                    OnPropertyChanged(nameof(TextoRecibos));
                    OnPropertyChanged(nameof(HayRecibos));
                    Refrescar();
                }
            }
        }

        public bool EsReponer { get => Solucion == RegistrarPerdidoPeticion.REPONER; set { if (value) Solucion = RegistrarPerdidoPeticion.REPONER; } }
        public bool EsAbonar { get => Solucion == RegistrarPerdidoPeticion.ABONAR; set { if (value && PuedeAbonar) Solucion = RegistrarPerdidoPeticion.ABONAR; } }

        /// <summary>Null si se puede abonar; si no (false o sin el campo en la API), por qué, de usted.</summary>
        public string MotivoNoAbonar => FormatoPerdidos.MotivoNoPuede(_propuesta.PuedeAbonar, _propuesta.MotivoNoPuedeAbonar);
        public bool PuedeAbonar => MotivoNoAbonar == null;
        public bool HayMotivoNoAbonar => !PuedeAbonar;

        public string TextoFacturaNoSeToca => TEXTO_FACTURA_NO_SE_TOCA;

        /// <summary>Lo que se va a hacer, en claro, según la opción elegida.</summary>
        public string QueVaAPasar => EsReponer
            ? "Se le vuelve a mandar al cliente lo que se ha perdido en una nota de entrega sin facturar (sin importes en el albarán, la etiqueta ni el reembolso)."
            : "Se le hace al cliente una rectificativa al precio de su factura. No entra stock en el almacén: no ha vuelto nada.";

        /// <summary>La API deja ver el coste (Dirección e Informática) y lo trae.</summary>
        public bool VeCoste => _propuesta.VeCoste;

        /// <summary>
        /// «Coste: 123,45 €, a la cuenta 62400016 (Pérdidas GLS), como gasto de la agencia.» Sin <see cref="VeCoste"/>, solo la cuenta, sin
        /// importe: «El coste irá a la cuenta 62400016 (Pérdidas GLS), como gasto de la agencia.»; sin cuenta ni coste visible, vacío.
        /// </summary>
        public string TextoCoste
        {
            get
            {
                string cuenta = string.IsNullOrWhiteSpace(_propuesta.CuentaCoste) ? null
                    : string.IsNullOrWhiteSpace(_propuesta.NombreCuentaCoste) ? _propuesta.CuentaCoste.Trim()
                    : $"{_propuesta.CuentaCoste.Trim()} ({_propuesta.NombreCuentaCoste.Trim()})";
                if (!VeCoste || !_propuesta.Coste.HasValue)
                {
                    return cuenta == null ? string.Empty : $"El coste irá a la cuenta {cuenta}, como gasto de la agencia.";
                }
                string coste = FormatoPerdidos.Importe(_propuesta.Coste);
                string todo = CambiadasLasCantidades ? " (de todo el envío; con las cantidades que ha cambiado será menos)" : string.Empty;
                return cuenta == null ? $"Coste: {coste}{todo}." : $"Coste: {coste}{todo}, a la cuenta {cuenta}, como gasto de la agencia.";
            }
        }

        public bool HayTextoCoste => !string.IsNullOrEmpty(TextoCoste);

        public bool HayRecibos => EsReponer && (_propuesta.EfectosARetener?.Count ?? 0) > 0;

        /// <summary>Qué recibo se retiene hasta que el cliente reciba la reposición.</summary>
        public string TextoRecibos
        {
            get
            {
                List<EfectoARetenerModel> efectos = (_propuesta.EfectosARetener ?? new List<EfectoARetenerModel>()).Where(e => e != null).ToList();
                if (efectos.Count == 0)
                {
                    return string.Empty;
                }
                return "Se retiene hasta que el cliente reciba la reposición: " + string.Join("; ", efectos.Select(e => e.Texto)) + ".";
            }
        }

        public bool RetenerRecibo { get => _retenerRecibo; set => SetProperty(ref _retenerRecibo, value); }

        public string TextoFacturas
        {
            get
            {
                List<string> facturas = _propuesta.TextosFacturas;
                return facturas.Count == 0 ? string.Empty
                    : facturas.Count == 1 ? $"Factura del envío: {facturas[0]}." : $"Facturas del envío: {string.Join(", ", facturas)}.";
            }
        }

        public List<string> Avisos { get; private set; } = new List<string>();
        public bool HayAvisos => Avisos.Count > 0;

        public string Motivo
        {
            get => _motivo;
            set
            {
                if (SetProperty(ref _motivo, value))
                {
                    Refrescar();
                }
            }
        }

        public bool CambiadasLasCantidades => Lineas.Any(l => l.Cantidad != l.CantidadOriginal);

        /// <summary>Alguna línea con cantidad y un motivo de 1 a <see cref="LONGITUD_MAXIMA_MOTIVO"/> caracteres.</summary>
        public bool PuedeAceptar => Lineas.Any(l => l.Cantidad > 0) && !string.IsNullOrEmpty(Solucion) && (!EsAbonar || PuedeAbonar)
            && MotivoObligatorioDialogViewModel.MotivoValido(Motivo, LONGITUD_MAXIMA_MOTIVO);

        /// <summary>«Registrar y volver a mandar» o «Registrar y abonar».</summary>
        public string TextoAceptar => EsReponer ? "Registrar y volver a mandar" : "Registrar y abonar";

        public RelayCommand AceptarCommand { get; }
        public RelayCommand CancelarCommand { get; }

        private void Refrescar()
        {
            OnPropertyChanged(nameof(PuedeAceptar));
            OnPropertyChanged(nameof(TextoAceptar));
            AceptarCommand?.NotifyCanExecuteChanged();
        }

        private void AlCambiarLinea(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LineaPerdidoEditable.Cantidad))
            {
                OnPropertyChanged(nameof(CambiadasLasCantidades));
                OnPropertyChanged(nameof(TextoCoste));
                OnPropertyChanged(nameof(HayTextoCoste));
                Refrescar();
            }
        }

        /// <summary>PURA. La petición con lo elegido: sin cambiar cantidades, sin lista (todas); si no, solo las que llevan cantidad.</summary>
        public RegistrarPerdidoPeticion Peticion()
        {
            return new RegistrarPerdidoPeticion
            {
                Solucion = Solucion,
                Lineas = CambiadasLasCantidades
                    ? Lineas.Where(l => l.Cantidad > 0).Select(l => new LineaPerdidoPeticion { NumeroOrden = l.NumeroOrden, Cantidad = l.Cantidad }).ToList()
                    : null,
                Motivo = Motivo?.Trim(),
                RetenerRecibo = EsReponer && RetenerRecibo,
                Ensayo = true
            };
        }

        private void Aceptar()
        {
            if (!PuedeAceptar)
            {
                return;
            }
            RaiseRequestClose(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo
            {
                { PARAMETRO_PETICION, Peticion() }
            }));
        }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            _propuesta = (parameters.ContainsKey(PARAMETRO_PROPUESTA) ? parameters.GetValue<EnvioPerdidoPropuestaModel>(PARAMETRO_PROPUESTA) : null)
                ?? new EnvioPerdidoPropuestaModel();
            foreach (LineaPerdidoEditable vieja in Lineas)
            {
                vieja.PropertyChanged -= AlCambiarLinea;
            }
            Lineas.Clear();
            foreach (LineaEnvioPerdidoModel linea in (_propuesta.Lineas ?? new List<LineaEnvioPerdidoModel>()).Where(l => l != null))
            {
                var editable = new LineaPerdidoEditable(linea, _propuesta.VeCoste);
                editable.PropertyChanged += AlCambiarLinea;
                Lineas.Add(editable);
            }
            Avisos = (_propuesta.Avisos ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
            Title = $"{GestorEnviosPerdidos.TITULO_PERDIDO}: envío {_propuesta.Envio}";
            Solucion = RegistrarPerdidoPeticion.REPONER;
            RetenerRecibo = true;
            Motivo = null;
            OnPropertyChanged(string.Empty);
            Refrescar();
        }
    }
}
