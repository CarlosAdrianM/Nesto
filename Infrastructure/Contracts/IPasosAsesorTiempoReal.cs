using System;

namespace Nesto.Infrastructure.Contracts
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26, punto 7 del contrato con la API): mientras el asesor piensa, la API manda por SignalR
    /// («asesorPaso» del AvisosHub, la misma conexión que la campana) el paso en el que va, SOLO al usuario que pregunta y solo si la
    /// pregunta llevaba su IdPeticion. Puede no llegar ninguno: nunca hace fallar la pregunta. Lo implementa
    /// <see cref="Shared.AvisosEnTiempoRealSignalR"/>.
    /// </summary>
    public interface IPasosAsesorTiempoReal
    {
        /// <summary>Ha llegado un paso. Llega en un hilo que no es el de la UI.</summary>
        event EventHandler<PasoAsesorTiempoReal> PasoAsesor;
    }

    /// <summary>Lo que manda la API por «asesorPaso».</summary>
    public sealed class PasoAsesorTiempoReal
    {
        public string IdPeticion { get; set; }
        /// <summary>ENTENDER, BUSCAR, ELEGIR, REPASO, DUDA o JUEZ.</summary>
        public string Paso { get; set; }
        /// <summary>«Buscando entre 2.453 productos…»: lo que se pinta.</summary>
        public string Texto { get; set; }
    }
}
