namespace Nesto.Modulos.Buscador.Views
{
    /// <summary>Cómo está todo cuando la ventana principal vuelve a activarse.</summary>
    public readonly record struct SituacionFoco
    {
        /// <summary>La pantalla del buscador se ve (con otra pestaña a la vista, no).</summary>
        public bool PantallaVisible { get; init; }
        /// <summary>La ventana principal está activa y no minimizada.</summary>
        public bool VentanaActiva { get; init; }
        /// <summary>Hay un diálogo modal abierto.</summary>
        public bool HayModal { get; init; }
        /// <summary>El foco ya está en la barra (lo ha devuelto WPF): no se toca, ni el cursor.</summary>
        public bool FocoEnLaBarra { get; init; }
        /// <summary>El foco está en otra caja donde se escribe, a la vista (p. ej. el buscador del menú lateral).</summary>
        public bool EscribiendoEnOtraCaja { get; init; }
        /// <summary>El foco está en otra ventana o en un desplegable.</summary>
        public bool FocoEnOtraVentana { get; init; }
        /// <summary>Hay un menú abierto (tiene el ratón capturado sin estar pulsado).</summary>
        public bool MenuAbierto { get; init; }
        /// <summary>Ha vuelto pulsando dentro de la ventana y aún no ha soltado: quitarle el foco a un botón anularía el clic.</summary>
        public bool RatonPulsado { get; init; }
    }

    public enum DecisionFoco
    {
        Nada,
        Tomar,
        /// <summary>Se vuelve a mirar al soltar el botón del ratón.</summary>
        EsperarAlRaton
    }

    /// <summary>
    /// Al volver a Nesto con la pantalla del buscador delante, la barra coge el foco sola (Carlos 30/12/26). PURA: cuándo sí y cuándo no.
    /// </summary>
    public static class ReglaFocoBuscador
    {
        public static DecisionFoco Decidir(SituacionFoco s)
        {
            if (!s.PantallaVisible || !s.VentanaActiva || s.HayModal || s.FocoEnLaBarra || s.EscribiendoEnOtraCaja || s.FocoEnOtraVentana
                || s.MenuAbierto)
            {
                return DecisionFoco.Nada;
            }
            return s.RatonPulsado ? DecisionFoco.EsperarAlRaton : DecisionFoco.Tomar;
        }
    }
}
