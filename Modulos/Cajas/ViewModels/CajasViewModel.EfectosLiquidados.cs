using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>
    /// «Pago de un efecto liquidado» (Carlos 11/12/26). Un cliente paga (en efectivo, con tarjeta o por transferencia; también en una
    /// tienda) un recibo domiciliado que ya está girado en una remesa (y que vendrá devuelto, a veces con los gastos) o cualquier otro
    /// efecto que ya figura cobrado. Con el interruptor encendido (lo ve cualquiera que cobre en Cajas, con cualquier forma de cobro),
    /// la lista de deudas cambia a los efectos liquidados del cliente (GET api/Cobros/EfectosLiquidados), se elige UNO y «Contabilizar»
    /// va por la API (POST api/Cobros/EfectoLiquidado) con la forma de cobro del botón (EFC, TAR o TRN) y la cuenta y el diario de la
    /// caja si se conocen (si no, los pone la API con los parámetros del usuario): ensayo → confirmación con lo que se va a contabilizar
    /// → real, con la misma clave. Qué se apunta lo decide la API según la estrategia. Apagado, todo como siempre.
    /// Aparte, la pestaña «Cobros reservados» (solo Administración, Dirección e Informática) lista los cobros reservados y permite
    /// liberarlos.
    /// </summary>
    public partial class CajasViewModel
    {
        /// <summary>Meses hacia atrás de los efectos liquidados que se piden a la API.</summary>
        public const int MESES_EFECTOS_LIQUIDADOS = 3;

        /// <summary>Cuántas veces como mucho se repite un 409 que pregunta (cada código una vez basta; es una red por si la API insiste).</summary>
        private const int MAX_PREGUNTAS = 3;

        private const string TITULO_LIBERAR = "Liberar el cobro reservado";

        private void CrearComandosEfectosLiquidados()
        {
            ActualizarCobrosReservadosCommand = new AsyncRelayCommand(CargarCobrosReservados, () => !EstaLeyendoCobrosReservados);
            LiberarCobroReservadoCommand = new AsyncRelayCommand(LiberarCobroReservado, () => CobroReservadoSeleccionado?.EsViva == true && !EstaLeyendoCobrosReservados);
        }

        /// <summary>
        /// Las reservas (la pestaña «Cobros reservados» y «Liberar»): Administración, Dirección e Informática (la API dice lo mismo: 403
        /// al resto). El pago de un efecto liquidado, en cambio, lo puede hacer cualquiera que cobre en Cajas.
        /// </summary>
        public bool PuedeGestionarCobrosReservados =>
            _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) ||
            _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) ||
            _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA);

        /// <summary>Carlos 11/12/26: el interruptor lo ve cualquiera que pueda cobrar en Cajas (también las tiendas), con cualquier forma de cobro.</summary>
        public bool MostrarInterruptorEfectoLiquidado => true;

        private bool _pagoEfectoLiquidado;
        /// <summary>El interruptor «Pago de un efecto liquidado».</summary>
        public bool PagoEfectoLiquidado
        {
            get => _pagoEfectoLiquidado;
            set
            {
                if (SetProperty(ref _pagoEfectoLiquidado, value))
                {
                    EfectoLiquidadoSeleccionado = null;
                    ListaEfectosLiquidados = [];
                    OnPropertyChanged(nameof(MostrarListaDeudas));
                    OnPropertyChanged(nameof(EstaVisibleImporteACuenta));
                    TotalCobrado = value ? 0 : ImporteDeudasSeleccionadas; // apagado: como estaba con las deudas marcadas
                    if (value)
                    {
                        _ = CargarEfectosLiquidadosSeguro();
                    }
                    (ContabilizarCobroCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>La lista de deudas de siempre (con el interruptor apagado).</summary>
        public bool MostrarListaDeudas => !PagoEfectoLiquidado;

        private ObservableCollection<EfectoLiquidado> _listaEfectosLiquidados = [];
        public ObservableCollection<EfectoLiquidado> ListaEfectosLiquidados
        {
            get => _listaEfectosLiquidados;
            set
            {
                if (SetProperty(ref _listaEfectosLiquidados, value))
                {
                    OnPropertyChanged(nameof(TextoListaEfectosLiquidados));
                }
            }
        }

        public string TextoListaEfectosLiquidados => !PagoEfectoLiquidado || ListaEfectosLiquidados?.Any() == true ? string.Empty
            : string.IsNullOrWhiteSpace(ClienteSeleccionado) ? "Elija el cliente."
            : $"El cliente no tiene efectos liquidados en los últimos {MESES_EFECTOS_LIQUIDADOS} meses.";

        private EfectoLiquidado _efectoLiquidadoSeleccionado;
        /// <summary>El efecto contra el que se paga (selección única). Propone como total cobrado el efecto más los gastos previstos.</summary>
        public EfectoLiquidado EfectoLiquidadoSeleccionado
        {
            get => _efectoLiquidadoSeleccionado;
            set
            {
                if (SetProperty(ref _efectoLiquidadoSeleccionado, value))
                {
                    if (value is not null)
                    {
                        TotalCobrado = value.ImportePropuesto;
                    }
                    OnPropertyChanged(nameof(TextoEfectoLiquidado));
                    (ContabilizarCobroCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Qué es el efecto elegido y lo que se propone cobrar.</summary>
        public string TextoEfectoLiquidado
        {
            get
            {
                EfectoLiquidado efecto = EfectoLiquidadoSeleccionado;
                if (efecto is null)
                {
                    return string.Empty;
                }
                string texto = $"{efecto.TextoEstrategia} {efecto.DocumentoEfecto}: {TextosEfectoLiquidado.Euros(efecto.Importe)}";
                if (efecto.GastosPrevistos != 0)
                {
                    texto += $" más {TextosEfectoLiquidado.Euros(efecto.GastosPrevistos)} de gastos previstos";
                }
                if (efecto.EsReciboGirado && efecto.FechaLimiteDevolucion.HasValue)
                {
                    texto += $". La devolución se espera hasta el {efecto.FechaLimiteDevolucion.Value:dd/MM/yyyy}";
                }
                if (!string.IsNullOrEmpty(efecto.TextoSituacion))
                {
                    texto += $". {efecto.TextoSituacion}";
                }
                return texto + ".";
            }
        }

        private async Task CargarEfectosLiquidadosSeguro()
        {
            try
            {
                await CargarEfectosLiquidados();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        internal async Task CargarEfectosLiquidados()
        {
            if (!PagoEfectoLiquidado)
            {
                return;
            }
            string cliente = ClienteSeleccionado;
            List<EfectoLiquidado> efectos;
            try
            {
                efectos = string.IsNullOrWhiteSpace(cliente) ? [] : await _clientesService.LeerEfectosLiquidados(cliente, MESES_EFECTOS_LIQUIDADOS) ?? [];
            }
            catch (CobrosApiException ex) when (ex.NoDisponible)
            {
                ApagarPorNoDisponible(ex);
                return;
            }
            catch (CobrosApiException ex)
            {
                _dialogService.ShowError(ex.Message);
                PagoEfectoLiquidado = false;
                return;
            }
            int? elegido = EfectoLiquidadoSeleccionado?.Id;
            ListaEfectosLiquidados = [.. efectos];
            EfectoLiquidadoSeleccionado = elegido.HasValue ? ListaEfectosLiquidados.FirstOrDefault(e => e.Id == elegido.Value) : null;
        }

        private void ApagarPorNoDisponible(CobrosApiException ex)
        {
            string detalle = string.IsNullOrWhiteSpace(ex?.Message) || ex.Message.Contains("(error ") ? string.Empty : Environment.NewLine + Environment.NewLine + ex.Message;
            _dialogService.ShowError(TextosEfectoLiquidado.NO_DISPONIBLE + detalle);
            PagoEfectoLiquidado = false;
        }

        /// <summary>EFC, TAR o TRN según el botón de la forma de cobro elegido (sin botón, la forma de pago seleccionada).</summary>
        internal string FormaPagoCobroEfectoLiquidado =>
            FormaPagoEfectivoSeleccionada ? Constantes.FormasPago.EFECTIVO
            : FormaPagoTarjetaSeleccionada ? Constantes.FormasPago.TARJETA
            : FormaPagoTransferenciaSeleccionada ? Constantes.FormasPago.TRANSFERENCIA
            : FormaPagoSeleccionada?.formaPago?.Trim();

        private static string SinBlancos(string texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        /// <summary>
        /// La petición del pago con lo que hay en pantalla (sin Ensayo ni Confirmar: los pone quien llama). La cuenta de cobro, el
        /// diario, la delegación y la forma de venta, los de un cobro normal de esta caja; si Nesto no los conoce, vacíos y los
        /// resuelve la API con los parámetros del usuario.
        /// </summary>
        internal CobroEfectoLiquidadoPeticion PeticionEfectoLiquidado(Guid clave)
        {
            EfectoLiquidado efecto = EfectoLiquidadoSeleccionado;
            return new CobroEfectoLiquidadoPeticion
            {
                Empresa = efecto.Empresa?.Trim(),
                Cliente = ClienteSeleccionado?.Trim(),
                Contacto = efecto.Contacto?.Trim(),
                NumOrdenEfecto = efecto.Id,
                Importe = Math.Round(TotalCobrado, 2, MidpointRounding.AwayFromZero),
                FechaCobro = FechaCobro.Date,
                FormaPago = FormaPagoCobroEfectoLiquidado,
                CuentaCobro = SinBlancos(CuentaCobro?.Cuenta),
                Diario = SinBlancos(_diarioCaja),
                Delegacion = SinBlancos(_delegacionUsuario),
                FormaVenta = SinBlancos(_formaVentaUsuario),
                ConceptoAdicional = string.IsNullOrWhiteSpace(ConceptoAdicionalCobros) ? null : ConceptoAdicionalCobros.Trim(),
                Clave = clave
            };
        }

        /// <summary>
        /// Llama a la API y, con un 409 que pregunta (COBRO_IMPORTE_NO_CUADRA o COBRO_REPETIDO con puedeConfirmar), enseña su mensaje: «Sí» repite con Confirmar = true (y la queda puesta para los
        /// pasos siguientes). Devuelve null si el usuario dice que no o si la API da un error (ya enseñado).
        /// </summary>
        private async Task<CobroEfectoLiquidadoRespuesta> LlamarPreguntando(CobroEfectoLiquidadoPeticion peticion)
        {
            for (int intento = 0; ; intento++)
            {
                CobrosApiException pregunta;
                try
                {
                    return await _clientesService.CobrarEfectoLiquidado(peticion);
                }
                catch (CobrosApiException ex) when (ex.EsPregunta && intento < MAX_PREGUNTAS)
                {
                    pregunta = ex;
                }
                if (!_dialogService.ShowConfirmationAnswer(TextosEfectoLiquidado.TITULO, pregunta.Message, true))
                {
                    return null;
                }
                peticion.Confirmar = true;
            }
        }

        internal async Task ContabilizarEfectoLiquidado()
        {
            if (EfectoLiquidadoSeleccionado is null)
            {
                _dialogService.ShowError("Elija el efecto liquidado contra el que se paga.");
                return;
            }
            if (TotalCobrado <= 0)
            {
                _dialogService.ShowError("Escriba el importe que ha pagado el cliente.");
                return;
            }
            if (string.IsNullOrWhiteSpace(FormaPagoCobroEfectoLiquidado))
            {
                _dialogService.ShowError("Elija la forma de cobro: efectivo, tarjeta o transferencia.");
                return;
            }

            CobroEfectoLiquidadoPeticion peticion = PeticionEfectoLiquidado(Guid.NewGuid()); // una clave por intento de cobro
            try
            {
                peticion.Ensayo = true;
                CobroEfectoLiquidadoRespuesta ensayo = await LlamarPreguntando(peticion);
                if (ensayo is null)
                {
                    return; // ha dicho que no: no se contabiliza nada
                }
                if (!_dialogService.ShowConfirmationAnswer(TextosEfectoLiquidado.TITULO, TextosEfectoLiquidado.ConfirmacionEnsayo(ensayo), true))
                {
                    return;
                }

                peticion.Ensayo = false;
                CobroEfectoLiquidadoRespuesta real = await LlamarPreguntando(peticion);
                if (real is null)
                {
                    return;
                }
                _dialogService.ShowNotification(TextosEfectoLiquidado.TITULO, TextosEfectoLiquidado.Hecho(real));
            }
            catch (CobrosApiException ex) when (ex.NoDisponible)
            {
                ApagarPorNoDisponible(ex);
                return;
            }
            catch (Exception ex)
            {
                // EFECTO_NO_LIQUIDADO, EFECTO_YA_DEVUELTO, COBRO_YA_RESERVADO, el importe por debajo del efecto, 400 (p. ej. la tienda
                // sin diario de caja), 403…: el mensaje de la API tal cual (no se ha contabilizado nada)
                _dialogService.ShowError(ex.Message);
                await CargarEfectosLiquidadosSeguro();
                return;
            }

            ConceptoAdicionalCobros = string.Empty;
            EntregaCliente = null;
            EfectoLiquidadoSeleccionado = null;
            CobroContabilizado?.Invoke(this, EventArgs.Empty);
            try
            {
                await CargarDatosIniciales();
                await CargarDeudasCliente(); // también vuelve a leer los efectos liquidados
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("El cobro está contabilizado, pero no se ha podido refrescar la caja: " + ex.Message);
            }
            TotalCobrado = 0;
        }

        // ---------------- Pestaña «Cobros reservados» ----------------

        /// <summary>La pestaña solo la ven Administración, Dirección e Informática.</summary>
        public bool MostrarCobrosReservados => PuedeGestionarCobrosReservados;

        private bool _mostrandoCobrosReservados;
        /// <summary>La pestaña está a la vista: la primera vez se lee la lista.</summary>
        public bool MostrandoCobrosReservados
        {
            get => _mostrandoCobrosReservados;
            set
            {
                if (SetProperty(ref _mostrandoCobrosReservados, value) && value && !_cobrosReservadosLeidos)
                {
                    _ = CargarCobrosReservados();
                }
            }
        }

        private bool _cobrosReservadosLeidos;

        public IReadOnlyList<string> EstadosCobrosReservados { get; } = ["", CobroReservado.ESTADO_RESERVADO, CobroReservado.ESTADO_AVISADO,
            CobroReservado.ESTADO_LIQUIDADO, CobroReservado.ESTADO_LIQUIDADO_EN_PARTE, CobroReservado.ESTADO_LIBERADO];

        private string _estadoCobrosReservados = string.Empty;
        /// <summary>Filtro por estado (vacío: todas, las vivas primero).</summary>
        public string EstadoCobrosReservados
        {
            get => _estadoCobrosReservados;
            set
            {
                if (SetProperty(ref _estadoCobrosReservados, value ?? string.Empty) && _cobrosReservadosLeidos)
                {
                    _ = CargarCobrosReservados();
                }
            }
        }

        private ObservableCollection<CobroReservado> _listaCobrosReservados = [];
        public ObservableCollection<CobroReservado> ListaCobrosReservados
        {
            get => _listaCobrosReservados;
            set => SetProperty(ref _listaCobrosReservados, value);
        }

        private CobroReservado _cobroReservadoSeleccionado;
        public CobroReservado CobroReservadoSeleccionado
        {
            get => _cobroReservadoSeleccionado;
            set
            {
                if (SetProperty(ref _cobroReservadoSeleccionado, value))
                {
                    (LiberarCobroReservadoCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }

        private string _textoCobrosReservados = string.Empty;
        /// <summary>Por qué la lista está vacía o no se ha podido leer.</summary>
        public string TextoCobrosReservados
        {
            get => _textoCobrosReservados;
            set => SetProperty(ref _textoCobrosReservados, value);
        }

        private bool _estaLeyendoCobrosReservados;
        public bool EstaLeyendoCobrosReservados
        {
            get => _estaLeyendoCobrosReservados;
            set
            {
                if (SetProperty(ref _estaLeyendoCobrosReservados, value))
                {
                    (ActualizarCobrosReservadosCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                    (LiberarCobroReservadoCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }

        public ICommand ActualizarCobrosReservadosCommand { get; private set; }
        public ICommand LiberarCobroReservadoCommand { get; private set; }

        internal async Task CargarCobrosReservados()
        {
            EstaLeyendoCobrosReservados = true;
            try
            {
                int? elegido = CobroReservadoSeleccionado?.Id;
                List<CobroReservado> cobros = await _clientesService.LeerCobrosReservados(EstadoCobrosReservados) ?? [];
                _cobrosReservadosLeidos = true;
                ListaCobrosReservados = [.. cobros];
                CobroReservadoSeleccionado = elegido.HasValue ? ListaCobrosReservados.FirstOrDefault(c => c.Id == elegido.Value) : null;
                TextoCobrosReservados = cobros.Any() ? string.Empty : "No hay cobros reservados.";
            }
            catch (CobrosApiException ex) when (ex.NoDisponible)
            {
                ListaCobrosReservados = [];
                TextoCobrosReservados = "Los cobros reservados todavía no están disponibles en el servidor.";
            }
            catch (Exception ex)
            {
                ListaCobrosReservados = [];
                TextoCobrosReservados = ex.Message;
            }
            finally
            {
                EstaLeyendoCobrosReservados = false;
            }
        }

        /// <summary>
        /// «Liberar» (solo las vivas: Reservado o Avisado): motivo (obligatorio) → ensayo → confirmación con lo que va a pasar y el
        /// motivo → real; después se vuelve a leer la lista. El motivo va en el ensayo y en el real (la API lo apunta en la reserva).
        /// Si cancela o lo deja vacío, no se llama a la API. La API devuelve la reserva (en el real, Liberado) y no toca la
        /// contabilidad: el cobro pasa a ser saldo libre del cliente.
        /// </summary>
        internal async Task LiberarCobroReservado()
        {
            CobroReservado cobro = CobroReservadoSeleccionado;
            if (cobro is null)
            {
                return;
            }
            string motivo = _dialogService.GetText(TITULO_LIBERAR,
                $"¿Por qué libera el cobro reservado al recibo {cobro.DocumentoEfecto}? Escriba el motivo (queda apuntado en la reserva).");
            if (motivo is null)
            {
                return; // ha cancelado
            }
            if (string.IsNullOrWhiteSpace(motivo))
            {
                _dialogService.ShowError("Para liberar el cobro reservado tiene que escribir el motivo.");
                return;
            }
            motivo = motivo.Trim();
            EstaLeyendoCobrosReservados = true;
            try
            {
                CobroReservado ensayo = await _clientesService.LiberarCobroReservado(cobro.Id, true, motivo);
                if (!_dialogService.ShowConfirmationAnswer(TITULO_LIBERAR, TextosEfectoLiquidado.ConfirmacionLiberar(cobro, ensayo, motivo), true))
                {
                    return;
                }
                CobroReservado real = await _clientesService.LiberarCobroReservado(cobro.Id, false, motivo);
                _dialogService.ShowNotification(TITULO_LIBERAR, TextosEfectoLiquidado.Liberado(cobro, real));
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaLeyendoCobrosReservados = false;
            }
            await CargarCobrosReservados();
        }
    }
}
