using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;

namespace ControlesUsuario.Notificaciones.GlobosCampana
{
    /// <summary>Quién pinta el globo que apunta a la campana. El de verdad es <see cref="PresentadorGloboCampanaWpf"/>.</summary>
    public interface IPresentadorGloboCampana
    {
        /// <summary>
        /// Lo enseña (en lugar del suyo anterior, si lo había). False si ahora no se puede: hay un consejo en pantalla o la campana
        /// no está a la vista.
        /// </summary>
        bool Mostrar(GloboCampana globo, Action alAceptar, Action alCerrar);

        void Cerrar();

        /// <summary>Se puede volver a intentar: ha terminado el consejo que había en pantalla.</summary>
        event EventHandler Libre;

        /// <summary>El globo se ha quitado solo (la campana ha dejado de verse) sin que lo hayan contestado.</summary>
        event EventHandler Retirado;
    }

    /// <summary>
    /// Carlos 30/12/26: los globos que apuntan a la campana para quien no la abre nunca, el de los avisos sin leer de esta semana y el de
    /// las dudas técnicas del asesor (formadoras). Qué sale lo dice <see cref="ReglaGlobosCampana"/>. Sin temporizadores ni llamadas de más:
    /// se vuelve a mirar cuando la campana refresca su contador (arranque, foco, SignalR…) y cuando el asesor lee cuántas dudas hay. Un
    /// globo nunca rompe nada: si algo falla, no hay globo.
    /// </summary>
    public sealed class GestorGlobosCampana
    {
        private readonly CampanaNotificacionesViewModel _campana;
        private readonly IPresentadorGloboCampana _presentador;
        private readonly IConfiguracion _configuracion;
        private readonly Action _contestarDudas;
        private readonly Func<DateTime> _ahora;
        private Task _lecturaVistos;
        private AvisosVistos _vistos;
        private int _dudas;
        private bool _dudasCerradas;
        private GloboCampana _actual;

        /// <param name="contestarDudas">Abre la pantalla donde se contestan las dudas técnicas.</param>
        public GestorGlobosCampana(CampanaNotificacionesViewModel campana, IPresentadorGloboCampana presentador, IConfiguracion configuracion,
            Action contestarDudas, Func<DateTime> ahora = null)
        {
            _campana = campana ?? throw new ArgumentNullException(nameof(campana));
            _presentador = presentador ?? throw new ArgumentNullException(nameof(presentador));
            _configuracion = configuracion;
            _contestarDudas = contestarDudas;
            _ahora = ahora ?? (() => DateTime.Now);
            _campana.SinLeerActualizadas += (s, e) => _ = EvaluarAsync();
            _campana.PropertyChanged += AlCambiarCampana;
            _presentador.Libre += (s, e) => _ = EvaluarAsync();
            _presentador.Retirado += (s, e) => _actual = null;
        }

        /// <summary>
        /// Cuántas dudas técnicas esperan la respuesta de este usuario (0 = no es formadora o ya las ha contestado: el globo se quita).
        /// Se llama en el hilo de la interfaz.
        /// </summary>
        public Task PonerDudasPendientes(int cuantas)
        {
            _dudas = cuantas;
            // Cerrado (o contestándolas): nada cambia hasta el siguiente arranque, y el de los avisos no sale encima de la pregunta
            return _dudasCerradas ? Task.CompletedTask : EvaluarAsync();
        }

        private void AlCambiarCampana(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(CampanaNotificacionesViewModel.PanelAbierto))
            {
                return;
            }
            _ = AlCambiarPanelAsync();
        }

        private async Task AlCambiarPanelAsync()
        {
            // Abrir la campana (con el globo o por su cuenta) es haber visto los avisos
            if (_campana.PanelAbierto && await HayQueEnsenarAvisosAsync())
            {
                ApuntarVistos();
            }
            await EvaluarAsync();
        }

        private async Task<bool> HayQueEnsenarAvisosAsync()
        {
            try
            {
                if (ReglaGlobosCampana.Recientes(_campana.SinLeer, _ahora()).Count == 0)
                {
                    return false;
                }
                await LeerVistosUnaVez();
                return Avisos() != null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GestorGlobosCampana] {ex.Message}");
                return false;
            }
        }

        private GloboCampana Avisos()
            => ReglaGlobosCampana.Avisos(_campana.SinLeer, _ahora(), _vistos, CampanaNotificacionesViewModel.TAMANO_PANEL);

        internal async Task EvaluarAsync()
        {
            try
            {
                GloboCampana avisos = await HayQueEnsenarAvisosAsync() ? Avisos() : null;
                GloboCampana toca = ReglaGlobosCampana.Elegir(ReglaGlobosCampana.Dudas(_dudas, _dudasCerradas), avisos, _campana.PanelAbierto);
                if (toca == _actual)
                {
                    return;
                }
                if (toca == null)
                {
                    Quitar();
                    return;
                }
                _actual = _presentador.Mostrar(toca, () => Responder(toca, aceptado: true), () => Responder(toca, aceptado: false)) ? toca : null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GestorGlobosCampana] {ex.Message}");
            }
        }

        private void Responder(GloboCampana globo, bool aceptado)
        {
            try
            {
                if (_actual != globo)
                {
                    return; // un segundo clic en el mismo botón
                }
                Quitar();
                if (globo.Tipo == TipoGloboCampana.DudasAsesor)
                {
                    _dudasCerradas = true;
                    if (aceptado)
                    {
                        // El de los avisos, si toca, saldrá en el siguiente refresco de la campana: no encima de la duda
                        _contestarDudas?.Invoke();
                        return;
                    }
                }
                else
                {
                    ApuntarVistos();
                    if (aceptado)
                    {
                        _campana.PanelAbierto = true;
                        return;
                    }
                }
                _ = EvaluarAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GestorGlobosCampana] {ex.Message}");
            }
        }

        private void Quitar()
        {
            _actual = null;
            _presentador.Cerrar();
        }

        // Una vez por sesión y solo si hay avisos de esta semana. Sin fila o sin conexión: como si no lo hubiera visto
        private Task LeerVistosUnaVez() => _lecturaVistos ??= LeerVistosAsync();

        private async Task LeerVistosAsync()
        {
            if (_configuracion == null)
            {
                return;
            }
            try
            {
                string valor = await _configuracion.leerParametro(CampanaNotificacionesViewModel.EMPRESA_POR_DEFECTO, Parametros.Claves.GloboAvisosSinLeerVisto);
                _vistos ??= AvisosVistos.Leer(valor);
            }
            catch (Exception)
            {
                // Como mucho sale una vez de más
            }
        }

        private void ApuntarVistos()
        {
            _vistos = ReglaGlobosCampana.TrasVerlos(_campana.SinLeer, _ahora(), _vistos);
            _ = GuardarVistosAsync(_vistos.ToString());
        }

        private async Task GuardarVistosAsync(string valor)
        {
            if (_configuracion == null)
            {
                return;
            }
            try
            {
                await _configuracion.GuardarParametro(CampanaNotificacionesViewModel.EMPRESA_POR_DEFECTO, Parametros.Claves.GloboAvisosSinLeerVisto, valor);
            }
            catch (Exception)
            {
                // Vale lo de la memoria mientras Nesto siga abierto
            }
        }
    }
}
