using Nesto.Modulos.Buscador.ViewModels;
using System.Windows.Controls;

namespace Nesto.Modulos.Buscador.Views
{
    public partial class BuscadorMenuBar : UserControl
    {
        public BuscadorMenuBar()
        {
            InitializeComponent();
        }

        public BuscadorMenuBar(BuscadorMenuBarViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }
    }
}
