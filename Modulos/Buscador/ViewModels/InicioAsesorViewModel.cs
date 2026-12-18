using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Menu;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Nesto.Modulos.Buscador.ViewModels
{
    public enum TipoSugerenciaInicio
    {
        /// <summary>«Preguntar al asesor: "texto"» (siempre la primera).</summary>
        Preguntar,
        /// <summary>El título de un grupo («Pantallas», «Productos»): no se puede elegir.</summary>
        Titulo,
        Pantalla,
        Producto,
    }

    /// <summary>Una fila de la lista de sugerencias de la pantalla principal.</summary>
    public class SugerenciaInicio : ObservableObject
    {
        private bool _seleccionada;

        public SugerenciaInicio(TipoSugerenciaInicio tipo, string texto, string detalle = null)
        {
            Tipo = tipo;
            Texto = texto ?? string.Empty;
            Detalle = detalle ?? string.Empty;
        }

        public TipoSugerenciaInicio Tipo { get; }
        public string Texto { get; }
        /// <summary>La ruta de la pantalla o la familia y medida del producto.</summary>
        public string Detalle { get; }
        public bool Seleccionable => Tipo != TipoSugerenciaInicio.Titulo;
        public bool EsTitulo => Tipo == TipoSugerenciaInicio.Titulo;
        public ResultadoBusquedaMenu Pantalla { get; init; }
        public string Producto { get; init; }

        public bool Seleccionada
        {
            get => _seleccionada;
            set => SetProperty(ref _seleccionada, value);
        }

        public override string ToString() => Texto;
    }

    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): la barra de la pantalla principal («el Google de la estética»). Solo la ve quien puede usar
    /// el asesor (<see cref="EstadoAsesor.PuedeUsar"/>); los demás siguen con la pantalla principal de siempre.
    /// <list type="bullet">
    /// <item>Al escribir (2 letras o más): «Preguntar al asesor» (siempre la primera, y la elegida), «Pantallas» (el catálogo del menú,
    /// con la regla de <see cref="FiltroCatalogoMenu"/>: solo las que puede abrir) y «Productos» (api/buscador, el del autocompletar,
    /// con el mismo retardo de escritura).</item>
    /// <item>Flechas para moverse (saltando los títulos), Intro abre la elegida, Esc limpia.</item>
    /// <item>Debajo, el reto de hoy y sus puntos (si la API tiene el juego).</item>
    /// </list>
    /// </summary>
    public class InicioAsesorViewModel : ObservableObject
    {
        public const string VISTA_ASESOR = "AsesorView";
        public const string VISTA_PRODUCTO = "ProductoView";
        public const string PARAMETRO_PRODUCTO = "numeroProductoParameter";
        public const string PARAMETRO_PREGUNTA = "preguntaAsesor";
        public const string PARAMETRO_MODO = "modoAsesor";
        public const string MODO_RETO = "reto";
        public const string MODO_MARCADOR = "marcador";
        public const string MODO_VALIDAR = "validar";
        public const string VISTA_GESTION = "GestionAsesorView";
        public const int RETARDO_PRODUCTOS_MS = 300;

        private readonly IServicioAsesor _servicio;
        private readonly IServicioNavegacion _navegacion;
        private readonly Func<CatalogoMenu> _catalogo;
        private readonly IServicioBusquedaAutocomplete _productos;
        private readonly Action<Exception, string> _registrarError;
        private readonly Func<int, CancellationToken, Task> _esperar;
        private CancellationTokenSource _cancelacionProductos;
        private string _texto = string.Empty;
        private SugerenciaInicio _seleccionada;
        private RetoAsesorModel _reto;
        private int? _validacionesPendientes;
        private string _error;

        public InicioAsesorViewModel(IServicioAsesor servicio, EstadoAsesor estado, IServicioNavegacion navegacion,
            Func<CatalogoMenu> catalogo, IServicioBusquedaAutocomplete productos, Action<Exception, string> registrarError = null,
            Func<int, CancellationToken, Task> esperar = null)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            Estado = estado ?? throw new ArgumentNullException(nameof(estado));
            _navegacion = navegacion ?? throw new ArgumentNullException(nameof(navegacion));
            _catalogo = catalogo ?? (() => CatalogoMenu.Vacio);
            _productos = productos;
            _registrarError = registrarError;
            _esperar = esperar ?? ((ms, token) => Task.Delay(ms, token));
            AbrirRetoCommand = new RelayCommand(AbrirReto, () => HayReto);
            AbrirValidarCommand = new RelayCommand(AbrirValidar, () => HayValidaciones);
            AbrirMarcadorCommand = new RelayCommand(AbrirMarcador);
            EjecutarCommand = new RelayCommand<SugerenciaInicio>(s => Ejecutar(s));
            Estado.PropertyChanged += OnEstadoCambiado;
        }

        public EstadoAsesor Estado { get; }

        public string TextoAyuda => ReglasPantallaAsesor.TEXTO_AYUDA_BARRA;

        public string Texto
        {
            get => _texto;
            set
            {
                if (SetProperty(ref _texto, value ?? string.Empty))
                {
                    Error = null;
                    ActualizarSugerencias();
                }
            }
        }

        public ObservableCollection<SugerenciaInicio> Sugerencias { get; } = new ObservableCollection<SugerenciaInicio>();

        public bool HaySugerencias => Sugerencias.Count > 0;

        public SugerenciaInicio Seleccionada
        {
            get => _seleccionada;
            set
            {
                if (value != null && !value.Seleccionable)
                {
                    return;
                }
                SugerenciaInicio anterior = _seleccionada;
                if (SetProperty(ref _seleccionada, value))
                {
                    if (anterior != null)
                    {
                        anterior.Seleccionada = false;
                    }
                    if (value != null)
                    {
                        value.Seleccionada = true;
                    }
                }
            }
        }

        /// <summary>No se ha podido abrir una pantalla (se enseña bajo la barra, sin diálogos).</summary>
        public string Error
        {
            get => _error;
            private set => SetProperty(ref _error, value);
        }

        public ICommand EjecutarCommand { get; }

        #region Reto y puntos

        public bool HayReto => _reto != null && !string.IsNullOrWhiteSpace(_reto.Pregunta);

        public string PreguntaReto => _reto?.Pregunta?.Trim() ?? string.Empty;

        public string DetalleReto => _reto == null ? string.Empty
            : _reto.PuntosPosibles > 0 ? $"Hasta {ReglasPantallaAsesor.TextoPuntos(_reto.PuntosPosibles)} · {ReglasPantallaAsesor.TextoValoradoPor(_reto.ValoradoPor)}"
            : ReglasPantallaAsesor.TextoValoradoPor(_reto.ValoradoPor);

        public bool HayMarcador => Estado.JuegoDisponible;

        public string TextoMarcador => Estado.TextoMarcador;

        public IRelayCommand AbrirRetoCommand { get; }

        /// <summary>Hay afirmaciones por validar (la carta, junto al reto).</summary>
        public bool HayValidaciones => _validacionesPendientes > 0;

        /// <summary>«Hay 3 afirmaciones por validar».</summary>
        public string TextoValidaciones => ReglasGestionAsesor.TextoValidacionesPendientes(_validacionesPendientes);

        public IRelayCommand AbrirValidarCommand { get; }

        public ICommand AbrirMarcadorCommand { get; }

        /// <summary>Lee el reto de hoy y el marcador (al enseñarse la pantalla principal). Nunca lanza: si falla, no se enseñan.</summary>
        public async Task CargarJuegoAsync()
        {
            try
            {
                MarcadorAsesorModel marcador = await _servicio.Marcador();
                Estado.Actualizar(marcador);
            }
            catch (AsesorApiException ex) when (ex.JuegoNoDisponible)
            {
                Estado.JuegoNoDisponible();
            }
            catch (Exception)
            {
                // Sin marcador: no se enseña la línea de los puntos
            }

            RetoAsesorModel reto = null;
            if (Estado.JuegoDisponible)
            {
                try
                {
                    reto = await _servicio.Reto();
                }
                catch (Exception)
                {
                    reto = null; // 204, error o sin el juego: nada
                }
            }
            int? validaciones = null;
            if (Estado.JuegoDisponible)
            {
                try
                {
                    validaciones = await _servicio.ValidacionesPendientes();
                }
                catch (Exception)
                {
                    validaciones = null;
                }
            }
            _validacionesPendientes = validaciones;
            OnPropertyChanged(nameof(HayValidaciones));
            OnPropertyChanged(nameof(TextoValidaciones));
            AbrirValidarCommand.NotifyCanExecuteChanged();
            _reto = reto;
            OnPropertyChanged(nameof(HayReto));
            OnPropertyChanged(nameof(PreguntaReto));
            OnPropertyChanged(nameof(DetalleReto));
            AbrirRetoCommand.NotifyCanExecuteChanged();
        }

        private void AbrirReto()
            => Navegar(VISTA_ASESOR, new ParametrosNavegacion { { PARAMETRO_MODO, MODO_RETO } });

        private void AbrirValidar()
            => Navegar(VISTA_ASESOR, new ParametrosNavegacion { { PARAMETRO_MODO, MODO_VALIDAR } });

        private void AbrirMarcador()
            => Navegar(VISTA_ASESOR, new ParametrosNavegacion { { PARAMETRO_MODO, MODO_MARCADOR } });

        private void OnEstadoCambiado(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(EstadoAsesor.TextoMarcador))
            {
                OnPropertyChanged(nameof(TextoMarcador));
            }
            else if (e.PropertyName == nameof(EstadoAsesor.JuegoDisponible))
            {
                OnPropertyChanged(nameof(HayMarcador));
            }
        }

        #endregion

        #region Sugerencias

        private void ActualizarSugerencias()
        {
            _cancelacionProductos?.Cancel();
            _cancelacionProductos = null;
            Sugerencias.Clear();
            Seleccionada = null;

            if (!ReglasPantallaAsesor.HaySugerencias(_texto))
            {
                if (!string.IsNullOrWhiteSpace(_texto))
                {
                    AnadirPreguntar();
                }
                OnPropertyChanged(nameof(HaySugerencias));
                return;
            }

            AnadirPreguntar();
            IReadOnlyList<ResultadoBusquedaMenu> pantallas;
            try
            {
                pantallas = FiltroCatalogoMenu.Filtrar(_catalogo(), _texto);
            }
            catch (Exception ex)
            {
                Registrar(ex, "filtrar las pantallas");
                pantallas = Array.Empty<ResultadoBusquedaMenu>();
            }
            if (pantallas.Count > 0)
            {
                Sugerencias.Add(new SugerenciaInicio(TipoSugerenciaInicio.Titulo, "Pantallas"));
                foreach (ResultadoBusquedaMenu pantalla in pantallas.Take(ReglasPantallaAsesor.MAXIMO_PANTALLAS))
                {
                    Sugerencias.Add(new SugerenciaInicio(TipoSugerenciaInicio.Pantalla, pantalla.Titulo, pantalla.Seccion) { Pantalla = pantalla });
                }
            }
            OnPropertyChanged(nameof(HaySugerencias));

            if (_productos != null)
            {
                _cancelacionProductos = new CancellationTokenSource();
                _ = BuscarProductosAsync(_texto, _cancelacionProductos.Token);
            }
        }

        private void AnadirPreguntar()
        {
            var preguntar = new SugerenciaInicio(TipoSugerenciaInicio.Preguntar, ReglasPantallaAsesor.TextoPreguntar(_texto));
            Sugerencias.Add(preguntar);
            Seleccionada = preguntar;
        }

        /// <summary>Los productos, tras el retardo de escritura (si se sigue escribiendo, se cancela y no se pide).</summary>
        private async Task BuscarProductosAsync(string texto, CancellationToken cancelacion)
        {
            try
            {
                await _esperar(RETARDO_PRODUCTOS_MS, cancelacion);
                if (cancelacion.IsCancellationRequested)
                {
                    return;
                }
                IList<AutocompleteItem> productos = await _productos.BuscarSugerenciasAsync(texto.Trim(), null,
                    ReglasPantallaAsesor.MAXIMO_PRODUCTOS, cancelacion);
                if (cancelacion.IsCancellationRequested || productos == null || productos.Count == 0)
                {
                    return;
                }
                Sugerencias.Add(new SugerenciaInicio(TipoSugerenciaInicio.Titulo, "Productos"));
                foreach (AutocompleteItem producto in productos.Take(ReglasPantallaAsesor.MAXIMO_PRODUCTOS))
                {
                    Sugerencias.Add(new SugerenciaInicio(TipoSugerenciaInicio.Producto, producto.Texto?.Trim(), DetalleProducto(producto))
                    {
                        Producto = producto.Id?.Trim()
                    });
                }
                OnPropertyChanged(nameof(HaySugerencias));
            }
            catch (OperationCanceledException)
            {
                // Se ha seguido escribiendo
            }
            catch (Exception ex)
            {
                Registrar(ex, "buscar productos");
            }
        }

        private static string DetalleProducto(AutocompleteItem producto)
        {
            string referencia = ReglasPantallaAsesor.TextoReferencia(producto.Id, producto.Tamanno, producto.UnidadMedida);
            string familia = producto.TextoSecundario?.Trim();
            return string.IsNullOrEmpty(familia) ? referencia : referencia + " · " + familia;
        }

        /// <summary>Flecha abajo (+1) o arriba (-1), saltando los títulos. Da la vuelta.</summary>
        public void Mover(int desplazamiento)
        {
            List<SugerenciaInicio> elegibles = Sugerencias.Where(s => s.Seleccionable).ToList();
            if (elegibles.Count == 0)
            {
                return;
            }
            int actual = Seleccionada == null ? -1 : elegibles.IndexOf(Seleccionada);
            int nuevo = actual < 0
                ? (desplazamiento >= 0 ? 0 : elegibles.Count - 1)
                : ((actual + desplazamiento) % elegibles.Count + elegibles.Count) % elegibles.Count;
            Seleccionada = elegibles[nuevo];
        }

        /// <summary>
        /// Intro (o clic): abre <paramref name="sugerencia"/> o la elegida; sin ninguna, pregunta al asesor. Devuelve si ha hecho algo.
        /// </summary>
        public bool Ejecutar(SugerenciaInicio sugerencia = null)
        {
            sugerencia ??= Seleccionada;
            string texto = _texto?.Trim();
            if (sugerencia == null || sugerencia.Tipo == TipoSugerenciaInicio.Preguntar)
            {
                if (string.IsNullOrEmpty(texto))
                {
                    return false;
                }
                Limpiar();
                return Navegar(VISTA_ASESOR, new ParametrosNavegacion { { PARAMETRO_PREGUNTA, texto } });
            }
            switch (sugerencia.Tipo)
            {
                case TipoSugerenciaInicio.Producto when !string.IsNullOrWhiteSpace(sugerencia.Producto):
                    Limpiar();
                    return Navegar(VISTA_PRODUCTO, new ParametrosNavegacion { { PARAMETRO_PRODUCTO, sugerencia.Producto } });
                case TipoSugerenciaInicio.Pantalla when sugerencia.Pantalla != null:
                    return AbrirPantalla(sugerencia.Pantalla);
                default:
                    return false;
            }
        }

        /// <summary>Esc: borra lo escrito.</summary>
        public void Cancelar() => Limpiar();

        private void Limpiar()
        {
            Texto = string.Empty;
        }

        /// <summary>El MISMO comando que el botón de la cinta, como «Buscar pantalla» (BuscadorMenu).</summary>
        private bool AbrirPantalla(ResultadoBusquedaMenu pantalla)
        {
            ElementoMenu elemento = pantalla.Elemento;
            ICommand comando = elemento.Comando;
            object parametro = elemento.ParametroComando;
            bool sePuede;
            try
            {
                sePuede = comando?.CanExecute(parametro) == true;
            }
            catch (Exception ex)
            {
                Registrar(ex, $"comprobar si se puede abrir «{pantalla.Titulo}»");
                sePuede = false;
            }
            if (!sePuede)
            {
                ActualizarSugerencias(); // ya no se puede usar: que deje de salir
                return false;
            }
            Limpiar();
            try
            {
                comando.Execute(parametro);
                return true;
            }
            catch (Exception ex)
            {
                Registrar(ex, $"abrir «{pantalla.Titulo}»");
                Error = $"No se ha podido abrir «{pantalla.Titulo}». Se ha registrado el error para revisarlo.";
                return false;
            }
        }

        #endregion

        private bool Navegar(string vista, ParametrosNavegacion parametros)
        {
            try
            {
                _navegacion.RequestNavigate("MainRegion", vista, parametros);
                return true;
            }
            catch (Exception ex)
            {
                Registrar(ex, "abrir " + vista);
                Error = "No se ha podido abrir la pantalla. Se ha registrado el error para revisarlo.";
                return false;
            }
        }

        private void Registrar(Exception error, string queHacia)
        {
            try
            {
                _registrarError?.Invoke(error, "Buscador asesor: " + queHacia);
            }
            catch
            {
                // El registro nunca rompe la pantalla
            }
        }
    }
}
