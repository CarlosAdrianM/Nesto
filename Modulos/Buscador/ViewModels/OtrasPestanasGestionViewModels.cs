using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.ViewModels
{
    #region Criterios del juego

    public class CriterioFilaViewModel
    {
        public CriterioFilaViewModel(CriterioJuegoModel modelo)
        {
            Modelo = modelo ?? new CriterioJuegoModel();
        }

        public CriterioJuegoModel Modelo { get; }
        public string Clave => Modelo.Clave?.Trim() ?? string.Empty;
        public string Pregunta => Modelo.Pregunta?.Trim() ?? string.Empty;
        public string Texto => Modelo.Texto?.Trim() ?? string.Empty;
        public string Productos => ReglasGestionAsesor.TextoProductos(Modelo.Productos);
        public bool Seguridad => Modelo.Seguridad;
        public bool Activo => Modelo.Activo;
        public string TextoActivo => Modelo.Activo ? "Activo" : "Desactivado";
        public string Autores => ReglasGestionAsesor.Enumerar(Modelo.Autores ?? new List<string>());
        public string TextoAceptado
            => string.Join(" · ", new[]
            {
                Modelo.Fecha.HasValue ? Modelo.Fecha.Value.ToString("dd/MM/yy") : null,
                string.IsNullOrWhiteSpace(Modelo.AceptadoPor) ? null : ReglasGestionAsesor.TextoDecididaPor(Modelo.AceptadoPor)
            }.Where(t => t != null));
        public string TextoUsos => Modelo.Usos.HasValue ? (Modelo.Usos.Value == 1 ? "1 respuesta" : $"{Modelo.Usos.Value} respuestas") : "—";
    }

    /// <summary>Pestaña «Criterios del juego»: la lista con activar o desactivar (con motivo; la API recarga el catálogo).</summary>
    public class CriteriosJuegoGestionViewModel : PestanaGestionViewModel
    {
        private readonly IServicioGestionAsesor _servicio;
        private CriterioFilaViewModel _seleccionado;
        private string _motivo;
        private bool _trabajando;

        public CriteriosJuegoGestionViewModel(IServicioGestionAsesor servicio, Action<AsesorApiException> anotar) : base(anotar)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            CambiarActivoCommand = new AsyncRelayCommand(CambiarActivoAsync, () => PuedeCambiar);
        }

        public ObservableCollection<CriterioFilaViewModel> Filas { get; } = new ObservableCollection<CriterioFilaViewModel>();

        public bool SinFilas => Cargada && Filas.Count == 0 && string.IsNullOrEmpty(Error);

        public CriterioFilaViewModel Seleccionado
        {
            get => _seleccionado;
            set
            {
                if (SetProperty(ref _seleccionado, value))
                {
                    OnPropertyChanged(nameof(TextoBotonActivo));
                    OnPropertyChanged(nameof(HaySeleccion));
                    CambiarActivoCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public bool HaySeleccion => _seleccionado != null;

        /// <summary>«Desactivar J12» / «Reactivar J12».</summary>
        public string TextoBotonActivo => _seleccionado == null ? "Desactivar"
            : (_seleccionado.Activo ? "Desactivar " : "Reactivar ") + _seleccionado.Clave;

        public string Motivo
        {
            get => _motivo;
            set
            {
                if (SetProperty(ref _motivo, value))
                {
                    CambiarActivoCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Desactivar pide motivo; reactivar, también (queda en el rastro).</summary>
        public bool PuedeCambiar => _seleccionado != null && !_trabajando && !string.IsNullOrWhiteSpace(_motivo);

        public IAsyncRelayCommand CambiarActivoCommand { get; }

        public override async Task CargarAsync()
        {
            Cargando = true;
            Error = null;
            string clave = _seleccionado?.Clave;
            try
            {
                List<CriterioJuegoModel> criterios = await _servicio.CriteriosDelJuego();
                Filas.Clear();
                foreach (CriterioJuegoModel criterio in criterios.Where(c => c != null))
                {
                    Filas.Add(new CriterioFilaViewModel(criterio));
                }
                Seleccionado = Filas.FirstOrDefault(f => f.Clave == clave);
            }
            catch (AsesorApiException ex)
            {
                Filas.Clear();
                Fallo(ex);
            }
            finally
            {
                Cargando = false;
                Cargada = true;
                OnPropertyChanged(nameof(SinFilas));
            }
        }

        public async Task CambiarActivoAsync()
        {
            CriterioFilaViewModel fila = _seleccionado;
            if (fila == null || _trabajando || string.IsNullOrWhiteSpace(_motivo))
            {
                return;
            }
            _trabajando = true;
            CambiarActivoCommand.NotifyCanExecuteChanged();
            Error = null;
            Resultado = null;
            bool activo = !fila.Activo;
            try
            {
                await _servicio.CambiarActivo(fila.Clave, new CambiarActivoCriterioModel { Activo = activo, Motivo = _motivo.Trim() });
                Motivo = string.Empty;
                await CargarAsync();
                Resultado = activo ? $"{fila.Clave} vuelve a estar activo: el asesor ya lo usa." : $"{fila.Clave} desactivado: el asesor ya no lo usa.";
            }
            catch (AsesorApiException ex)
            {
                Fallo(ex);
            }
            finally
            {
                _trabajando = false;
                CambiarActivoCommand.NotifyCanExecuteChanged();
            }
        }
    }

    #endregion

    #region Retos

    public class RetoFilaViewModel : ObservableObject
    {
        public RetoFilaViewModel(RetoGestionModel modelo)
        {
            Modelo = modelo ?? new RetoGestionModel();
        }

        public RetoGestionModel Modelo { get; private set; }
        public int Mensaje => Modelo.Mensaje;
        public string Pregunta => Modelo.Pregunta?.Trim() ?? string.Empty;
        public string Motivo => Modelo.MotivoRegla?.Trim() ?? string.Empty;
        public string Usuario => Modelo.Usuario?.Trim() ?? string.Empty;
        public string TextoOpciones => Modelo.Opciones == 1 ? "1 opción" : $"{Modelo.Opciones} opciones";
        public string TextoFecha => Modelo.Fecha.HasValue ? Modelo.Fecha.Value.ToString("dd/MM/yyyy") : string.Empty;
        public string TextoValoraciones => Modelo.Valoraciones == 1 ? "1 valoración" : $"{Modelo.Valoraciones} valoraciones";
        public string TextoDecision => ReglasGestionAsesor.TextoDecisionReto(Modelo.AMano, Modelo.AptoPorRegla);
        public bool EsApto => ReglasGestionAsesor.EsAptoFinal(Modelo.AMano, Modelo.AptoPorRegla);
        public bool AMano => Modelo.AMano.HasValue;

        public void Actualizar(RespuestaDecisionRetoModel decision)
        {
            if (decision == null)
            {
                return;
            }
            Modelo.AMano = decision.Apto;
            Modelo.AptoPorRegla = decision.AptoPorRegla;
            Modelo.Apto = ReglasGestionAsesor.EsAptoFinal(decision.Apto, decision.AptoPorRegla);
            if (!string.IsNullOrWhiteSpace(decision.Motivo))
            {
                Modelo.MotivoRegla = decision.Motivo;
            }
            OnPropertyChanged(nameof(TextoDecision));
            OnPropertyChanged(nameof(EsApto));
            OnPropertyChanged(nameof(AMano));
            OnPropertyChanged(nameof(Motivo));
        }
    }

    /// <summary>Pestaña «Retos»: los mensajes que pueden salir como reto, con «Apto», «No apto» o «Según la regla».</summary>
    public class RetosGestionViewModel : PestanaGestionViewModel
    {
        private readonly IServicioGestionAsesor _servicio;
        private OpcionFiltro _filtro;

        public RetosGestionViewModel(IServicioGestionAsesor servicio, Action<AsesorApiException> anotar) : base(anotar)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            Filtros = new List<OpcionFiltro>
            {
                new OpcionFiltro("Todos", "Todos"),
                new OpcionFiltro("Aptos", "Aptos"),
                new OpcionFiltro("NoAptos", "No aptos"),
                new OpcionFiltro("AMano", "Decididos a mano")
            };
            _filtro = Filtros[0];
            AptoCommand = new AsyncRelayCommand<RetoFilaViewModel>(f => DecidirAsync(f, true));
            NoAptoCommand = new AsyncRelayCommand<RetoFilaViewModel>(f => DecidirAsync(f, false));
            SegunReglaCommand = new AsyncRelayCommand<RetoFilaViewModel>(f => DecidirAsync(f, null));
        }

        public IReadOnlyList<OpcionFiltro> Filtros { get; }

        public OpcionFiltro Filtro
        {
            get => _filtro;
            set
            {
                if (value != null && SetProperty(ref _filtro, value))
                {
                    _ = CargarAsync();
                }
            }
        }

        public const int TAMANO = 100;

        public ObservableCollection<RetoFilaViewModel> Filas { get; } = new ObservableCollection<RetoFilaViewModel>();

        private int _total;

        /// <summary>«Se ven 100 de 137» si hay más de lo que se pinta.</summary>
        public int Total
        {
            get => _total;
            private set
            {
                if (SetProperty(ref _total, value))
                {
                    OnPropertyChanged(nameof(TextoTotal));
                }
            }
        }

        public string TextoTotal => _total > Filas.Count ? $"Se ven los {Filas.Count} más recientes de {_total}." : $"{_total} mensajes.";

        public bool SinFilas => Cargada && Filas.Count == 0 && string.IsNullOrEmpty(Error);

        public IAsyncRelayCommand<RetoFilaViewModel> AptoCommand { get; }
        public IAsyncRelayCommand<RetoFilaViewModel> NoAptoCommand { get; }
        public IAsyncRelayCommand<RetoFilaViewModel> SegunReglaCommand { get; }

        public override async Task CargarAsync()
        {
            Cargando = true;
            Error = null;
            try
            {
                ListaRetosModel retos = await _servicio.Retos(_filtro?.Valor, 1, TAMANO);
                Total = retos?.Total ?? 0;
                Filas.Clear();
                foreach (RetoGestionModel reto in (retos?.Filas ?? new List<RetoGestionModel>()).Where(r => r != null))
                {
                    Filas.Add(new RetoFilaViewModel(reto));
                }
            }
            catch (AsesorApiException ex)
            {
                Filas.Clear();
                Fallo(ex);
            }
            finally
            {
                Cargando = false;
                Cargada = true;
                OnPropertyChanged(nameof(SinFilas));
                OnPropertyChanged(nameof(TextoTotal));
            }
        }

        public async Task DecidirAsync(RetoFilaViewModel fila, bool? apto)
        {
            if (fila == null)
            {
                return;
            }
            Error = null;
            Resultado = null;
            try
            {
                RespuestaDecisionRetoModel decision = await _servicio.DecidirReto(fila.Mensaje, apto);
                fila.Actualizar(decision ?? new RespuestaDecisionRetoModel { Mensaje = fila.Mensaje, Apto = apto, AptoPorRegla = fila.Modelo.AptoPorRegla });
                Resultado = $"Mensaje {fila.Mensaje}: {fila.TextoDecision.ToLowerInvariant()}.";
            }
            catch (AsesorApiException ex)
            {
                Fallo(ex);
            }
        }
    }

    #endregion

    #region Clasificación y puntos

    /// <summary>
    /// Pestaña «Clasificación y puntos»: el marcador completo, «dar o quitar puntos» con motivo (siempre con ensayo antes: «Apuntar» solo
    /// se enciende tras ver qué pasaría con esos mismos datos) y las cuentas fuera del marcador.
    /// </summary>
    public class PuntosGestionViewModel : PestanaGestionViewModel
    {
        private readonly IServicioGestionAsesor _servicio;
        private MarcadorAsesorViewModel _marcador;
        private string _usuario;
        private string _puntos;
        private string _motivo;
        private string _ensayado;
        private string _resultadoPuntos;
        private string _errorPuntos;
        private bool _trabajando;
        private string _nuevoFuera;
        private bool _fueraCambiado;
        private string _errorFuera;
        private string _resultadoFuera;
        private string _motivoFuera;

        public PuntosGestionViewModel(IServicioGestionAsesor servicio, Action<AsesorApiException> anotar) : base(anotar)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            EnsayoPuntosCommand = new AsyncRelayCommand(() => PuntosAsync(ensayo: true), () => !_trabajando);
            ApuntarPuntosCommand = new AsyncRelayCommand(() => PuntosAsync(ensayo: false), () => PuedeApuntar);
            AnadirFueraCommand = new RelayCommand(AnadirFuera, () => !string.IsNullOrWhiteSpace(_nuevoFuera));
            QuitarFueraCommand = new RelayCommand<string>(QuitarFuera);
            GuardarFueraCommand = new AsyncRelayCommand(GuardarFueraAsync, () => _fueraCambiado && !string.IsNullOrWhiteSpace(_motivoFuera));
        }

        public MarcadorAsesorViewModel Marcador
        {
            get => _marcador;
            private set => SetProperty(ref _marcador, value);
        }

        /// <summary>Los usuarios del marcador, para elegir a quién dar o quitar puntos.</summary>
        public ObservableCollection<string> Usuarios { get; } = new ObservableCollection<string>();

        public ObservableCollection<string> FueraDelMarcador { get; } = new ObservableCollection<string>();

        /// <summary>La fiabilidad de cada votante (afirmaciones de control): «usuario1 · 40 votos · Fiable: 6 de 7 de control».</summary>
        public ObservableCollection<VotanteFilaViewModel> Votantes { get; } = new ObservableCollection<VotanteFilaViewModel>();

        public bool HayVotantes => Votantes.Count > 0;

        public override async Task CargarAsync()
        {
            Cargando = true;
            Error = null;
            try
            {
                MarcadorAsesorModel marcador = await _servicio.Marcador();
                Marcador = new MarcadorAsesorViewModel(marcador);
                Usuarios.Clear();
                foreach (string usuario in (marcador?.Total ?? new List<PuestoMarcadorModel>()).Concat(marcador?.Semana ?? new List<PuestoMarcadorModel>())
                    .Select(p => p?.Usuario?.Trim()).Where(u => !string.IsNullOrEmpty(u)).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(u => u, StringComparer.OrdinalIgnoreCase))
                {
                    Usuarios.Add(usuario);
                }
            }
            catch (AsesorApiException ex)
            {
                Fallo(ex);
            }
            try
            {
                List<VotanteAsesorModel> votantes = await _servicio.Votantes();
                Votantes.Clear();
                foreach (VotanteAsesorModel v in (votantes ?? new List<VotanteAsesorModel>()).Where(v => !string.IsNullOrWhiteSpace(v?.Usuario))
                    .OrderBy(v => v.Cuenta).ThenByDescending(v => v.Votos))
                {
                    Votantes.Add(new VotanteFilaViewModel(v));
                }
            }
            catch (AsesorApiException)
            {
                // Sin la lista de votantes (API antigua o sin tablas): no se pinta
                Votantes.Clear();
            }
            OnPropertyChanged(nameof(HayVotantes));
            try
            {
                List<string> fuera = await _servicio.FueraDelMarcador();
                PonerFuera(fuera);
                ErrorFuera = null;
            }
            catch (AsesorApiException ex)
            {
                ErrorFuera = ex.GestionSinTablas ? ReglasGestionAsesor.TEXTO_SIN_TABLAS : ReglasGestionAsesor.MensajeError(ex);
            }
            finally
            {
                Cargando = false;
                Cargada = true;
            }
        }

        #region Dar o quitar puntos

        public string Usuario
        {
            get => _usuario;
            set
            {
                if (SetProperty(ref _usuario, value))
                {
                    ApuntarPuntosCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Texto: positivo da, negativo quita.</summary>
        public string Puntos
        {
            get => _puntos;
            set
            {
                if (SetProperty(ref _puntos, value))
                {
                    ApuntarPuntosCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public string MotivoPuntos
        {
            get => _motivo;
            set
            {
                if (SetProperty(ref _motivo, value))
                {
                    ApuntarPuntosCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public string ResultadoPuntos
        {
            get => _resultadoPuntos;
            private set => SetProperty(ref _resultadoPuntos, value);
        }

        public string ErrorPuntos
        {
            get => _errorPuntos;
            private set => SetProperty(ref _errorPuntos, value);
        }

        /// <summary>Solo tras un ensayo con estos mismos datos.</summary>
        public bool PuedeApuntar => !_trabajando && _ensayado != null && _ensayado == Huella();

        public IAsyncRelayCommand EnsayoPuntosCommand { get; }
        public IAsyncRelayCommand ApuntarPuntosCommand { get; }

        private string Huella() => $"{_usuario?.Trim()}|{_puntos?.Trim()}|{_motivo?.Trim()}";

        public async Task PuntosAsync(bool ensayo)
        {
            ErrorPuntos = null;
            string falta = ReglasGestionAsesor.FaltaEnPuntosAMano(_usuario, _puntos, _motivo, out int valor);
            if (falta != null)
            {
                ErrorPuntos = falta;
                return;
            }
            if (!ensayo && !PuedeApuntar)
            {
                return;
            }
            _trabajando = true;
            NotificarPuntos();
            try
            {
                RespuestaPuntosAManoModel respuesta = await _servicio.Puntos(new PuntosAManoModel
                {
                    Usuario = _usuario.Trim(),
                    Concepto = PuntosAManoModel.CONCEPTO_AJUSTE,
                    Puntos = valor,
                    Motivo = _motivo.Trim(),
                    Ensayo = ensayo
                });
                ResultadoPuntos = ReglasGestionAsesor.TextoResultadoPuntos(respuesta);
                if (ensayo)
                {
                    _ensayado = Huella();
                }
                else
                {
                    _ensayado = null;
                    _puntos = string.Empty;
                    _motivo = string.Empty;
                    OnPropertyChanged(nameof(Puntos));
                    OnPropertyChanged(nameof(MotivoPuntos));
                    await RefrescarMarcadorAsync();
                }
            }
            catch (AsesorApiException ex)
            {
                ErrorPuntos = ReglasGestionAsesor.MensajeError(ex);
            }
            finally
            {
                _trabajando = false;
                NotificarPuntos();
            }
        }

        private async Task RefrescarMarcadorAsync()
        {
            try
            {
                Marcador = new MarcadorAsesorViewModel(await _servicio.Marcador());
            }
            catch (AsesorApiException)
            {
                // El marcador de antes: lo apuntado ya está dicho
            }
        }

        private void NotificarPuntos()
        {
            OnPropertyChanged(nameof(PuedeApuntar));
            EnsayoPuntosCommand.NotifyCanExecuteChanged();
            ApuntarPuntosCommand.NotifyCanExecuteChanged();
        }

        #endregion

        #region Fuera del marcador

        public string NuevoFuera
        {
            get => _nuevoFuera;
            set
            {
                if (SetProperty(ref _nuevoFuera, value))
                {
                    AnadirFueraCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public bool FueraCambiado
        {
            get => _fueraCambiado;
            private set
            {
                if (SetProperty(ref _fueraCambiado, value))
                {
                    GuardarFueraCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Por qué se cambia la lista (queda en el rastro).</summary>
        public string MotivoFuera
        {
            get => _motivoFuera;
            set
            {
                if (SetProperty(ref _motivoFuera, value))
                {
                    GuardarFueraCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public string ErrorFuera
        {
            get => _errorFuera;
            private set => SetProperty(ref _errorFuera, value);
        }

        public string ResultadoFuera
        {
            get => _resultadoFuera;
            private set => SetProperty(ref _resultadoFuera, value);
        }

        public IRelayCommand AnadirFueraCommand { get; }
        public IRelayCommand<string> QuitarFueraCommand { get; }
        public IAsyncRelayCommand GuardarFueraCommand { get; }

        private void PonerFuera(IEnumerable<string> usuarios)
        {
            FueraDelMarcador.Clear();
            foreach (string usuario in (usuarios ?? Enumerable.Empty<string>()).Where(u => !string.IsNullOrWhiteSpace(u)))
            {
                FueraDelMarcador.Add(usuario.Trim());
            }
            FueraCambiado = false;
        }

        private void AnadirFuera()
        {
            string usuario = _nuevoFuera?.Trim();
            if (string.IsNullOrEmpty(usuario))
            {
                return;
            }
            // Sin dominio, como lo guarda el juego
            int barra = usuario.LastIndexOf('\\');
            if (barra >= 0)
            {
                usuario = usuario.Substring(barra + 1);
            }
            if (usuario.Length > 0 && FueraDelMarcador.All(u => !string.Equals(u, usuario, StringComparison.OrdinalIgnoreCase)))
            {
                FueraDelMarcador.Add(usuario);
                FueraCambiado = true;
                ResultadoFuera = null;
            }
            NuevoFuera = string.Empty;
        }

        private void QuitarFuera(string usuario)
        {
            if (usuario != null && FueraDelMarcador.Remove(usuario))
            {
                FueraCambiado = true;
                ResultadoFuera = null;
            }
        }

        public async Task GuardarFueraAsync()
        {
            ErrorFuera = null;
            try
            {
                List<string> guardados = await _servicio.GuardarFueraDelMarcador(FueraDelMarcador.ToList(), _motivoFuera);
                PonerFuera(guardados);
                MotivoFuera = string.Empty;
                ResultadoFuera = "Guardado. Esas cuentas ya no salen en la clasificación.";
                await RefrescarMarcadorAsync();
            }
            catch (AsesorApiException ex)
            {
                ErrorFuera = ex.GestionSinTablas ? ReglasGestionAsesor.TEXTO_SIN_TABLAS : ReglasGestionAsesor.MensajeError(ex);
            }
        }

        #endregion
    }

    #endregion

    /// <summary>Un votante con su fiabilidad (solo supervisión).</summary>
    public class VotanteFilaViewModel
    {
        public VotanteFilaViewModel(VotanteAsesorModel modelo)
        {
            Usuario = modelo?.Usuario?.Trim() ?? string.Empty;
            Votos = modelo?.Votos ?? 0;
            Cuenta = modelo?.Cuenta != false;
            TextoFiabilidad = modelo == null || modelo.Contestadas <= 0
                ? "Sin afirmaciones de control todavía"
                : ReglasGestionAsesor.TextoFiabilidad(modelo.Contestadas, modelo.Aciertos, Cuenta)
                  + (modelo.Porcentaje.HasValue ? $" ({modelo.Porcentaje.Value:0} %)" : string.Empty);
        }

        public string Usuario { get; }
        public int Votos { get; }
        public bool Cuenta { get; }
        public string TextoFiabilidad { get; }
        public string TextoVotos => Votos == 1 ? "1 voto" : $"{Votos} votos";
    }
}
