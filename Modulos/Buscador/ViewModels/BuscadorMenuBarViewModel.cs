using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Buscador.Services;
using System;
using System.ComponentModel;
using System.Windows.Input;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): el botón «Asesor» de la cinta (y, por el catálogo, del menú lateral y de la búsqueda de
    /// pantallas), para volver a preguntar con pestañas abiertas (la pantalla principal queda DEBAJO de ellas). Solo se ve si el
    /// usuario puede usar el asesor. No usa Ctrl+K (es «Buscar pantalla»).
    /// </summary>
    public class BuscadorMenuBarViewModel : ObservableObject
    {
        private readonly IServicioNavegacion _navegacion;

        public BuscadorMenuBarViewModel(IServicioNavegacion navegacion, EstadoAsesor estado)
        {
            _navegacion = navegacion ?? throw new ArgumentNullException(nameof(navegacion));
            Estado = estado ?? throw new ArgumentNullException(nameof(estado));
            AbrirAsesorCommand = new RelayCommand(AbrirAsesor, () => Estado.PuedeUsar);
            PropertyChangedEventManager.AddHandler(Estado, OnEstadoCambiado, nameof(EstadoAsesor.PuedeUsar));
        }

        public EstadoAsesor Estado { get; }

        public bool PuedeUsarAsesor => Estado.PuedeUsar;

        public IRelayCommand AbrirAsesorCommand { get; }

        private void AbrirAsesor() => _navegacion.RequestNavigate("MainRegion", InicioAsesorViewModel.VISTA_ASESOR);

        private void OnEstadoCambiado(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(nameof(PuedeUsarAsesor));
            AbrirAsesorCommand.NotifyCanExecuteChanged();
        }
    }
}
