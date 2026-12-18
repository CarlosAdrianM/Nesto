using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Modulos.Buscador.Models;
using System;
using System.Windows.Input;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>Algo de la pantalla junto a lo que se animan los puntos ganados («+2»).</summary>
    public interface IConPuntosAnimados
    {
        /// <summary>«+2»; la vista anima cada vez que cambia (se vacía antes para que el mismo valor vuelva a animarse).</summary>
        string PuntosAnimados { get; set; }
    }

    /// <summary>Lo que comparten las tarjetas de producto (opción, nombrado y echado en falta): textos ya preparados.</summary>
    public class ProductoTarjetaViewModel : ObservableObject, IConPuntosAnimados
    {
        private string _puntosAnimados;

        public ProductoTarjetaViewModel(ProductoAsesorModel producto, Action<string> verFicha)
        {
            Modelo = producto ?? new ProductoAsesorModel();
            VerFichaCommand = new RelayCommand(() => verFicha?.Invoke(Producto), () => !string.IsNullOrWhiteSpace(Producto));
        }

        public ProductoAsesorModel Modelo { get; }
        public string Producto => Modelo.Producto?.Trim();
        public string Nombre => string.IsNullOrWhiteSpace(Modelo.Nombre) ? Producto : Modelo.Nombre.Trim();
        public string Referencia => ReglasPantallaAsesor.TextoReferencia(Modelo.Producto, Modelo.Tamano, Modelo.UnidadMedida);
        public string Precio => ReglasPantallaAsesor.TextoPrecio(Modelo.Precio);
        public string Disponible => ReglasPantallaAsesor.TextoDisponible(Modelo.Disponible);
        public bool SinStock => ReglasPantallaAsesor.SinStock(Modelo.Disponible);
        public string PorQue => Modelo.PorQue?.Trim();
        public bool HayPorQue => !string.IsNullOrWhiteSpace(Modelo.PorQue);
        public string UrlFoto => string.IsNullOrWhiteSpace(Modelo.UrlFoto) ? null : Modelo.UrlFoto.Trim();
        public bool HayFoto => UrlFoto != null;
        public ICommand VerFichaCommand { get; }

        public string PuntosAnimados
        {
            get => _puntosAnimados;
            set => SetProperty(ref _puntosAnimados, value);
        }
    }

    /// <summary>
    /// Una opción de una respuesta de recomendar, con los gestos del juego: «La recomendaría» / «No encaja» (con «¿Por qué?») y
    /// moverla de sitio. Cada gesto se lo dice al turno, que guarda la valoración completa.
    /// </summary>
    public class TarjetaOpcionViewModel : ProductoTarjetaViewModel
    {
        private readonly TurnoAsesorViewModel _turno;
        private string _juicio;
        private string _motivo;

        public TarjetaOpcionViewModel(ProductoAsesorModel producto, TurnoAsesorViewModel turno, Action<string> verFicha)
            : base(producto, verFicha)
        {
            _turno = turno ?? throw new ArgumentNullException(nameof(turno));
            RecomendariaCommand = new RelayCommand(() => Juzgar(JuicioOpcionModel.RECOMENDARIA));
            NoEncajaCommand = new RelayCommand(() => Juzgar(JuicioOpcionModel.NO_ENCAJA));
            IzquierdaCommand = new RelayCommand(() => _turno.MoverTarjeta(this, -1));
            DerechaCommand = new RelayCommand(() => _turno.MoverTarjeta(this, +1));
        }

        /// <summary>null (sin juzgar), «Recomendaria» o «NoEncaja».</summary>
        public string Juicio
        {
            get => _juicio;
            private set
            {
                if (SetProperty(ref _juicio, value))
                {
                    OnPropertyChanged(nameof(Recomendaria));
                    OnPropertyChanged(nameof(NoEncaja));
                }
            }
        }

        public bool Recomendaria => _juicio == JuicioOpcionModel.RECOMENDARIA;
        public bool NoEncaja => _juicio == JuicioOpcionModel.NO_ENCAJA;

        /// <summary>«¿Por qué? (opcional)» de un «No encaja»: se guarda al salir de la casilla.</summary>
        public string Motivo
        {
            get => _motivo;
            set
            {
                if (SetProperty(ref _motivo, value) && NoEncaja)
                {
                    _turno.Guardar(this);
                }
            }
        }

        public ICommand RecomendariaCommand { get; }
        public ICommand NoEncajaCommand { get; }
        public ICommand IzquierdaCommand { get; }
        public ICommand DerechaCommand { get; }

        /// <summary>Pulsar el que ya está elegido lo quita (vuelve a «sin juzgar»).</summary>
        private void Juzgar(string juicio)
        {
            Juicio = _juicio == juicio ? null : juicio;
            _turno.Guardar(this);
        }

        /// <summary>Al cargar una charla guardada: lo que ya había valorado, sin guardar otra vez.</summary>
        internal void Restaurar(string juicio, string motivo)
        {
            _juicio = juicio;
            _motivo = motivo;
            OnPropertyChanged(nameof(Juicio));
            OnPropertyChanged(nameof(Recomendaria));
            OnPropertyChanged(nameof(NoEncaja));
            OnPropertyChanged(nameof(Motivo));
        }

        public JuicioOpcionModel ComoJuicio()
            => string.IsNullOrEmpty(_juicio) ? null : new JuicioOpcionModel { Producto = Producto, Juicio = _juicio, Motivo = _motivo };
    }

    /// <summary>Un producto que el usuario echa en falta, con «¿Por qué lo recomendaría? (opcional)» y la X para quitarlo.</summary>
    public class ProductoEnFaltaViewModel : ObservableObject, IConPuntosAnimados
    {
        private readonly TurnoAsesorViewModel _turno;
        private string _motivo;
        private string _puntosAnimados;

        public ProductoEnFaltaViewModel(string producto, string nombre, TurnoAsesorViewModel turno)
        {
            Producto = producto?.Trim();
            Nombre = string.IsNullOrWhiteSpace(nombre) ? Producto : nombre.Trim();
            _turno = turno ?? throw new ArgumentNullException(nameof(turno));
            QuitarCommand = new RelayCommand(() => _turno.QuitarEnFalta(this));
        }

        public string Producto { get; }
        public string Nombre { get; }
        public string Referencia => "Ref. " + Producto;

        public string Motivo
        {
            get => _motivo;
            set
            {
                if (SetProperty(ref _motivo, value))
                {
                    _turno.Guardar(this);
                }
            }
        }

        internal void Restaurar(string motivo)
        {
            _motivo = motivo;
            OnPropertyChanged(nameof(Motivo));
        }

        public ICommand QuitarCommand { get; }

        public string PuntosAnimados
        {
            get => _puntosAnimados;
            set => SetProperty(ref _puntosAnimados, value);
        }
    }

    /// <summary>Una respuesta posible a la pregunta clave: un botón que la manda como continuación de la charla.</summary>
    public class RespuestaPosibleViewModel
    {
        public RespuestaPosibleViewModel(string texto, ICommand responder)
        {
            Texto = texto?.Trim() ?? string.Empty;
            ResponderCommand = responder;
        }

        public string Texto { get; }
        public ICommand ResponderCommand { get; }
    }
}
