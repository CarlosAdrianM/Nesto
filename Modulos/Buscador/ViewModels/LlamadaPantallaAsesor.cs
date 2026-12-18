using System;
using System.Windows.Input;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>Lo que la ventana tiene que hacer después de pulsar Ctrl+K, la lupa o Esc.</summary>
    public enum AccionPantallaAsesor
    {
        /// <summary>Nada (p. ej. Esc sin pestañas: no hay nada que cerrar).</summary>
        Nada,
        /// <summary>Se enseña encima de las pestañas: barra limpia, foco en la barra y el reto y los puntos.</summary>
        Ensenar,
        /// <summary>Ya estaba a la vista (sin pestañas): solo el foco en la barra.</summary>
        Enfocar,
        /// <summary>Se esconde: el foco vuelve a la pestaña activa.</summary>
        Esconder,
    }

    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): cuándo se ve la pantalla de la barra de búsqueda en la ventana principal. Sin pestañas, siempre
    /// (como hasta ahora). Con pestañas abiertas se puede LLAMAR encima de ellas, sin cerrarlas, como una pestaña nueva del navegador:
    /// con Ctrl+K o la lupa junto a la campana (las dos, conmutador), y se esconde con Esc con la barra vacía, al abrir algo desde ella
    /// o con cualquier cambio de pestañas.
    /// <para>
    /// <see cref="BuscarCommand"/> es el Ctrl+K de la ventana: decide AL PULSARSE (lo de «puede usar el asesor» llega tarde, tras
    /// Loaded). Sin el asesor montado, hace lo de siempre: el Ctrl+K del menú lateral (<see cref="AtajoDeSiempre"/>) o, con la cinta,
    /// nada (no se puede ejecutar, así que la tecla sigue su camino como antes).
    /// </para>
    /// Sin WPF: la ventana pregunta <see cref="Visible"/> y hace lo que diga <see cref="AccionPantallaAsesor"/>.
    /// </summary>
    public sealed class LlamadaPantallaAsesor
    {
        private readonly Func<int> _pestanasAbiertas;

        public LlamadaPantallaAsesor(Func<int> pestanasAbiertas)
        {
            _pestanasAbiertas = pestanasAbiertas ?? (() => 0);
            BuscarCommand = new ComandoBuscar(this);
        }

        /// <summary>Quien puede usar el asesor tiene la pantalla montada (se sabe tras Loaded).</summary>
        public bool Montada { get; private set; }

        /// <summary>Llamada con Ctrl+K o la lupa encima de las pestañas abiertas.</summary>
        public bool LlamadaAMano { get; private set; }

        /// <summary>El Ctrl+K de siempre (la búsqueda del menú lateral); null con la cinta.</summary>
        public ICommand AtajoDeSiempre { get; set; }

        /// <summary>Ctrl+K: la pantalla del asesor si está montada; si no, el de siempre.</summary>
        public ICommand BuscarCommand { get; }

        /// <summary>Lo que hay que hacer tras ejecutar <see cref="BuscarCommand"/> con el asesor montado (lo hace la ventana).</summary>
        public event Action<AccionPantallaAsesor> AccionPedida;

        private bool HayPestanas
        {
            get
            {
                try
                {
                    return _pestanasAbiertas() > 0;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public bool Visible => Montada && (!HayPestanas || LlamadaAMano);

        public void Montar() => Montada = true;

        /// <summary>Ctrl+K o la lupa: con pestañas, la enseña o la esconde; sin pestañas ya está a la vista y solo se enfoca la barra.</summary>
        public AccionPantallaAsesor Conmutar()
        {
            if (!Montada)
            {
                return AccionPantallaAsesor.Nada;
            }
            if (!HayPestanas)
            {
                LlamadaAMano = false;
                return AccionPantallaAsesor.Enfocar;
            }
            LlamadaAMano = !LlamadaAMano;
            return LlamadaAMano ? AccionPantallaAsesor.Ensenar : AccionPantallaAsesor.Esconder;
        }

        /// <summary>Esc con la barra vacía (o fuera de la barra): se esconde si está llamada encima de pestañas; sin pestañas, nada.</summary>
        public AccionPantallaAsesor Cerrar()
        {
            if (!Montada || !LlamadaAMano || !HayPestanas)
            {
                return AccionPantallaAsesor.Nada;
            }
            LlamadaAMano = false;
            return AccionPantallaAsesor.Esconder;
        }

        /// <summary>
        /// Se ha abierto algo desde la barra (aunque no abra pestaña, p. ej. un vídeo en el navegador): se esconde si estaba llamada.
        /// </summary>
        public AccionPantallaAsesor ResultadoAbierto() => Cerrar();

        /// <summary>
        /// Se añade, se quita o se elige otra pestaña: deja de estar llamada (sin pestañas se sigue viendo, como hasta ahora). La ventana
        /// compara <see cref="Visible"/> antes y después: aquí no se mueve el foco (lo lleva la pestaña nueva).
        /// </summary>
        public void PestanasCambiadas() => LlamadaAMano = false;

        private sealed class ComandoBuscar : ICommand
        {
            private readonly LlamadaPantallaAsesor _llamada;

            public ComandoBuscar(LlamadaPantallaAsesor llamada)
            {
                _llamada = llamada;
            }

            // Sin CommandManager: el KeyBinding pregunta CanExecute al pulsar la tecla
            public event EventHandler CanExecuteChanged { add { } remove { } }

            public bool CanExecute(object parameter)
            {
                if (_llamada.Montada)
                {
                    return true;
                }
                try
                {
                    return _llamada.AtajoDeSiempre?.CanExecute(parameter) == true;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            public void Execute(object parameter)
            {
                if (_llamada.Montada)
                {
                    _llamada.AccionPedida?.Invoke(_llamada.Conmutar());
                    return;
                }
                if (_llamada.AtajoDeSiempre?.CanExecute(parameter) == true)
                {
                    _llamada.AtajoDeSiempre.Execute(parameter);
                }
            }
        }
    }
}
