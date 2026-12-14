using System.Windows.Controls;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// NestoAPI#918 corte 3: «Club Oro y Platino». La lógica está en <see cref="ClubOroPlatinoViewModel"/>, que se lee a sí mismo al llegar
    /// (IReceptorNavegacion): desde la cinta (Clientes › Club) o desde un aviso del club en la campana.
    /// </summary>
    public partial class ClubOroPlatinoView : UserControl
    {
        public ClubOroPlatinoView(ClubOroPlatinoViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }
    }
}
