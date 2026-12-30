using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>El reloj de la rotación: un DispatcherTimer en la vista y uno simulado en las pruebas.</summary>
    public interface ITemporizadorRotacion
    {
        event EventHandler Tic;

        /// <summary>Empieza a contar desde cero.</summary>
        void Iniciar(TimeSpan intervalo);

        void Parar();
    }

    /// <summary>
    /// Buscador asesor (Carlos 30/12/26): el texto de fondo de la barra rota para que se vea qué se le puede preguntar al asesor: el
    /// inicial, un ejemplo, el inicial, otro ejemplo… Sin ejemplos se queda fijo en el inicial. El temporizador solo corre mientras el
    /// texto se ve (caja vacía, vista visible y ventana activa): Nesto se usa por escritorio remoto. Es rotación de interfaz: no pide datos.
    /// </summary>
    public class RotacionTextoAyuda : ObservableObject
    {
        public static readonly TimeSpan INTERVALO = TimeSpan.FromSeconds(2);
        public const string PREFIJO_EJEMPLO = "Ejemplo: ";

        private readonly string _inicial;
        private readonly Func<int, int> _azar;
        private List<string> _ejemplos = new List<string>();
        private int _siguiente;
        private string _ejemplo;
        private string _ultimo;
        private ITemporizadorRotacion _temporizador;
        private bool _cajaVacia = true;
        private bool _seVe;
        private bool _corriendo;

        /// <param name="azar">Un número de 0 a n-1 (para barajar); en las pruebas, uno fijo.</param>
        public RotacionTextoAyuda(string inicial, Func<int, int> azar = null)
        {
            _inicial = inicial ?? string.Empty;
            _azar = azar ?? Random.Shared.Next;
        }

        /// <summary>Lo que se pinta de fondo en la caja.</summary>
        public string Texto => _ejemplo == null ? _inicial : PREFIJO_EJEMPLO + _ejemplo;

        /// <summary>El ejemplo que se está viendo, sin el prefijo; null con el texto inicial.</summary>
        public string Ejemplo => _ejemplo;

        /// <summary>Cómo aceptarlo (al pasar el ratón); null si no se está viendo ningún ejemplo.</summary>
        public string AyudaTecla => _ejemplo == null ? null : "Pulse la flecha derecha (→) para escribir este ejemplo en la caja";

        public bool Corriendo => _corriendo;

        /// <summary>Al escribir se para; al vaciar la caja se reanuda por el texto inicial.</summary>
        public bool CajaVacia
        {
            get => _cajaVacia;
            set
            {
                if (_cajaVacia != value)
                {
                    _cajaVacia = value;
                    Reiniciar();
                }
            }
        }

        /// <summary>La vista está visible y su ventana, activa y sin minimizar. Al dejar de verse se queda como esté.</summary>
        public bool SeVe
        {
            get => _seVe;
            set
            {
                if (_seVe != value)
                {
                    _seVe = value;
                    Evaluar();
                }
            }
        }

        public void PonerEjemplos(IEnumerable<string> ejemplos)
        {
            _ejemplos = (ejemplos ?? Enumerable.Empty<string>())
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(EnUnaLinea)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            _siguiente = 0;
            Reiniciar();
        }

        /// <summary>Vuelve al texto inicial y, si corre, cuenta otra vez desde cero.</summary>
        public void Reiniciar()
        {
            PonerEjemplo(null);
            Parar();
            Evaluar();
        }

        /// <summary>La vista, al cargarse, pone su temporizador.</summary>
        public void Enganchar(ITemporizadorRotacion temporizador)
        {
            Soltar();
            _temporizador = temporizador;
            if (_temporizador != null)
            {
                _temporizador.Tic += OnTic;
            }
            Evaluar();
        }

        /// <summary>La vista, al descargarse: se para y se suelta. Se puede llamar más de una vez.</summary>
        public void Soltar()
        {
            Parar();
            if (_temporizador != null)
            {
                _temporizador.Tic -= OnTic;
                _temporizador = null;
            }
        }

        private void OnTic(object sender, EventArgs e)
        {
            if (_corriendo) // un tic que ya estuviera en la cola al parar no cambia nada
            {
                PonerEjemplo(_ejemplo == null ? SiguienteEjemplo() : null);
            }
        }

        private void Evaluar()
        {
            bool debeCorrer = _temporizador != null && _ejemplos.Count > 0 && _cajaVacia && _seVe;
            if (!debeCorrer)
            {
                Parar();
            }
            else if (!_corriendo)
            {
                _corriendo = true;
                _temporizador.Iniciar(INTERVALO);
            }
        }

        private void Parar()
        {
            if (_corriendo)
            {
                _corriendo = false;
                _temporizador?.Parar();
            }
        }

        private void PonerEjemplo(string ejemplo)
        {
            if (_ejemplo != ejemplo)
            {
                _ejemplo = ejemplo;
                OnPropertyChanged(nameof(Texto));
                OnPropertyChanged(nameof(Ejemplo));
                OnPropertyChanged(nameof(AyudaTecla));
            }
        }

        /// <summary>El siguiente de la lista. Agotada, se vuelve a empezar barajada y sin repetir seguido el último que se vio.</summary>
        private string SiguienteEjemplo()
        {
            if (_siguiente >= _ejemplos.Count)
            {
                Barajar();
                _siguiente = 0;
            }
            _ultimo = _ejemplos[_siguiente++];
            return _ultimo;
        }

        private void Barajar()
        {
            for (int i = _ejemplos.Count - 1; i > 0; i--)
            {
                int j = _azar(i + 1);
                (_ejemplos[i], _ejemplos[j]) = (_ejemplos[j], _ejemplos[i]);
            }
            if (_ejemplos.Count > 1 && _ejemplos[0] == _ultimo)
            {
                (_ejemplos[0], _ejemplos[^1]) = (_ejemplos[^1], _ejemplos[0]);
            }
        }

        private static string EnUnaLinea(string texto)
            => string.Join(" ", texto.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
    }
}
