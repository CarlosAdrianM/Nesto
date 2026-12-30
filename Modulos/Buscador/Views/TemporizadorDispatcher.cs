using Nesto.Modulos.Buscador.ViewModels;
using System;
using System.Windows.Threading;

namespace Nesto.Modulos.Buscador.Views
{
    /// <summary>El reloj de verdad de <see cref="RotacionTextoAyuda"/>, en el hilo de la interfaz y con la prioridad más baja útil.</summary>
    internal sealed class TemporizadorDispatcher : ITemporizadorRotacion
    {
        private readonly DispatcherTimer _timer = new DispatcherTimer(DispatcherPriority.Background);

        public event EventHandler Tic
        {
            add => _timer.Tick += value;
            remove => _timer.Tick -= value;
        }

        public void Iniciar(TimeSpan intervalo)
        {
            _timer.Stop();
            _timer.Interval = intervalo;
            _timer.Start();
        }

        public void Parar() => _timer.Stop();
    }
}
