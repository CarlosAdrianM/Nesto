using Nesto.Modulos.Buscador.Models;
using System;

namespace Nesto.Modulos.Buscador.Services
{
    /// <summary>
    /// Punto 7 del contrato: los pasos del asesor en vivo («Entendiendo su pregunta…») por SignalR, evento «asesorPaso». Puede no
    /// existir: sin él, la pestaña enseña un texto fijo con progreso indeterminado (nunca textos que cambian con un temporizador).
    /// </summary>
    public interface IPasosAsesorEnVivo
    {
        /// <summary>Llega en un hilo que no es el de la interfaz.</summary>
        event EventHandler<PasoAsesorEnVivo> PasoRecibido;
    }

    /// <summary>Sin pasos en vivo (lo que hay mientras la API no los mande).</summary>
    public sealed class SinPasosAsesorEnVivo : IPasosAsesorEnVivo
    {
        public event EventHandler<PasoAsesorEnVivo> PasoRecibido
        {
            add { }
            remove { }
        }
    }
}

namespace Nesto.Modulos.Buscador.Services
{
    /// <summary>
    /// Los pasos que llegan por la conexión de SignalR de Nesto (<see cref="Nesto.Infrastructure.Contracts.IPasosAsesorTiempoReal"/>).
    /// Se engancha a la fuente una sola vez (vive lo que Nesto) y reparte a quien escuche.
    /// </summary>
    public sealed class PasosAsesorPorSignalR : IPasosAsesorEnVivo
    {
        public PasosAsesorPorSignalR(Nesto.Infrastructure.Contracts.IPasosAsesorTiempoReal fuente)
        {
            if (fuente != null)
            {
                fuente.PasoAsesor += (s, paso) =>
                {
                    if (paso == null)
                    {
                        return;
                    }
                    PasoRecibido?.Invoke(this, new Models.PasoAsesorEnVivo { IdPeticion = paso.IdPeticion, Paso = paso.Paso, Texto = paso.Texto });
                };
            }
        }

        public event EventHandler<Models.PasoAsesorEnVivo> PasoRecibido;
    }
}
