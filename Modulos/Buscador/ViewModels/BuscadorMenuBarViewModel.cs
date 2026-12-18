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
            AbrirGestionCommand = new RelayCommand(AbrirGestion, () => Estado.PuedeUsar && Estado.EsGestor);
            PropertyChangedEventManager.AddHandler(Estado, OnEstadoCambiado, nameof(EstadoAsesor.PuedeUsar));
            PropertyChangedEventManager.AddHandler(Estado, OnEstadoCambiado, nameof(EstadoAsesor.EsGestor));
        }

        public EstadoAsesor Estado { get; }

        public bool PuedeUsarAsesor => Estado.PuedeUsar;

        public IRelayCommand AbrirAsesorCommand { get; }

        /// <summary>«Gestión» (supervisión del juego): solo Dirección e Informática (<c>EsGestor</c> de Puede; si no viene, no).</summary>
        public bool EsGestorAsesor => Estado.PuedeUsar && Estado.EsGestor;

        public IRelayCommand AbrirGestionCommand { get; }

        private void AbrirAsesor() => _navegacion.RequestNavigate("MainRegion", InicioAsesorViewModel.VISTA_ASESOR);

        private void AbrirGestion() => _navegacion.RequestNavigate("MainRegion", InicioAsesorViewModel.VISTA_GESTION);

        private void OnEstadoCambiado(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(nameof(PuedeUsarAsesor));
            OnPropertyChanged(nameof(EsGestorAsesor));
            AbrirAsesorCommand.NotifyCanExecuteChanged();
            AbrirGestionCommand.NotifyCanExecuteChanged();
        }
    }
}
