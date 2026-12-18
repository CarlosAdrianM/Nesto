using CommunityToolkit.Mvvm.ComponentModel;
using Nesto.Modulos.Buscador.Models;
using System;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.Services
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): lo que comparten la pantalla principal, la pestaña «Asesor» y el botón del menú (una sola
    /// instancia para todo Nesto):
    /// <list type="bullet">
    /// <item>Si el usuario puede usar el asesor (<c>GET …/Puede</c>, una vez por sesión). Falso, error o sin conexión = no: la pantalla
    /// principal de siempre.</item>
    /// <item>Sus puntos y su puesto de la semana, para que el contador sea el mismo en la pantalla principal y en la pestaña.</item>
    /// <item>Si el juego está disponible: deja de estarlo en cuanto la API dice que no tiene sus tablas (503
    /// BUSCADOR_ASESOR_JUEGO_SIN_TABLAS) o una API anterior no tiene la ruta; entonces todo lo del juego se esconde.</item>
    /// </list>
    /// </summary>
    public class EstadoAsesor : ObservableObject
    {
        private readonly IServicioAsesor _servicio;
        private readonly object _candado = new object();
        private Task<bool> _comprobacion;
        private bool _puedeUsar;
        private bool _juegoDisponible;
        private int _total;
        private int? _puestoSemana;
        private string _usuario;
        private bool _esGestor;

        public EstadoAsesor(IServicioAsesor servicio)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
        }

        /// <summary>La API ha dicho que sí. Mientras no se sabe, false.</summary>
        public bool PuedeUsar
        {
            get => _puedeUsar;
            private set
            {
                if (SetProperty(ref _puedeUsar, value))
                {
                    PuedeUsarCambiado?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>Cambia <see cref="PuedeUsar"/> (en el hilo de quien comprobó).</summary>
        public event EventHandler PuedeUsarCambiado;

        /// <summary>
        /// Asesor · Gestión: además supervisa el asesor (Dirección e Informática, <c>EsGestor</c> de GET …/Puede). Solo entonces se ven
        /// los botones de «Gestión». Mientras no se sabe, false.
        /// </summary>
        public bool EsGestor
        {
            get => _esGestor;
            private set => SetProperty(ref _esGestor, value);
        }

        /// <summary>Se ha leído el marcador o ha llegado algún punto: el juego se enseña.</summary>
        public bool JuegoDisponible
        {
            get => _juegoDisponible;
            private set => SetProperty(ref _juegoDisponible, value);
        }

        public int Total
        {
            get => _total;
            private set
            {
                if (SetProperty(ref _total, value))
                {
                    OnPropertyChanged(nameof(TextoMarcador));
                }
            }
        }

        public int? PuestoSemana
        {
            get => _puestoSemana;
            private set
            {
                if (SetProperty(ref _puestoSemana, value))
                {
                    OnPropertyChanged(nameof(TextoMarcador));
                }
            }
        }

        /// <summary>El usuario del marcador (para resaltar su fila).</summary>
        public string Usuario
        {
            get => _usuario;
            private set => SetProperty(ref _usuario, value);
        }

        /// <summary>«34 puntos · 3.º esta semana».</summary>
        public string TextoMarcador => ReglasPantallaAsesor.TextoMarcadorCorto(Total, PuestoSemana);

        /// <summary>
        /// Pregunta a la API si puede (una vez por sesión: las llamadas a la vez comparten la misma). Devuelve <see cref="PuedeUsar"/>.
        /// Nunca lanza. Un error no se guarda: la siguiente llamada lo vuelve a intentar.
        /// </summary>
        public Task<bool> ComprobarAsync()
        {
            lock (_candado)
            {
                if (_comprobacion == null || (_comprobacion.IsCompleted && !_comprobado))
                {
                    _comprobacion = Comprobar();
                }
                return _comprobacion;
            }
        }

        private bool _comprobado;

        private async Task<bool> Comprobar()
        {
            bool? puede;
            try
            {
                puede = await _servicio.Puede();
            }
            catch (Exception)
            {
                puede = null;
            }
            _comprobado = puede.HasValue;
            if (puede == true)
            {
                try
                {
                    EsGestor = await _servicio.EsGestor();
                }
                catch (Exception)
                {
                    EsGestor = false;
                }
            }
            PuedeUsar = puede == true;
            return PuedeUsar;
        }

        /// <summary>Lo que dice el marcador (yo).</summary>
        public void Actualizar(MarcadorAsesorModel marcador)
        {
            if (marcador?.Yo == null)
            {
                return;
            }
            JuegoDisponible = true;
            Usuario = marcador.Yo.Usuario;
            PuestoSemana = marcador.Yo.PuestoSemana;
            Total = marcador.Yo.Puntos;
        }

        /// <summary>Lo que devuelve una pregunta o una valoración: el total nuevo. Sin puntos (null), nada.</summary>
        public void ActualizarTotal(int? total)
        {
            if (!total.HasValue)
            {
                return;
            }
            JuegoDisponible = true;
            Total = total.Value;
        }

        /// <summary>La API no tiene el juego (sin tablas o una versión anterior): se esconde.</summary>
        public void JuegoNoDisponible() => JuegoDisponible = false;
    }
}
