using Nesto.Modulos.Buscador.ViewModels;
using System.Windows.Controls;

namespace Nesto.Modulos.Buscador.Views
{
    /// <summary>
    /// Asesor · Gestión (Carlos 18/12/26): la supervisión del juego para Dirección e Informática. Solo pinta; todo está en
    /// <see cref="GestionAsesorViewModel"/>.
    /// </summary>
    public partial class GestionAsesorView : UserControl
    {
        public GestionAsesorView()
        {
            InitializeComponent();
        }

        public GestionAsesorView(GestionAsesorViewModel viewModel) : this()
        {
            DataContext = viewModel;
        }
    }
}
