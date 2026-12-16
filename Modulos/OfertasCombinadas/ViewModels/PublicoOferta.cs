using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;

namespace Nesto.Modulos.OfertasCombinadas.ViewModels
{
    /// <summary>
    /// Textos de «Para quién» y «En la web» (ofertas solo para profesionales, 16/12/26). Los de «Solo profesionales»
    /// y «Profesionales y público» son los mismos que el desplegable de audiencia de las campañas.
    /// </summary>
    public static class TextosPublicoOferta
    {
        public const string SIN_ELEGIR = "Todos (sin elegir)";
        public const string SOLO_PROFESIONALES = "Solo profesionales";
        public const string PROFESIONALES_Y_PUBLICO = "Profesionales y público";

        public const string TOOLTIP_DESTINATARIOS =
            "Solo profesionales: si el cliente es de público final, el pedido con esta oferta pide autorización.\n" +
            "Profesionales y público: vale para todos los clientes.\n" +
            "Todos (sin elegir): vale para todos, como siempre.";
        public const string TOOLTIP_EN_LA_WEB = "La tienda online la aplica en el carrito.";
        public const string TOOLTIP_WEB_SIN_DESTINATARIOS =
            "Para ponerla en la web, elija antes «Para quién»: solo profesionales, o profesionales y público.";
        public const string TOOLTIP_DENEGADA =
            "Una oferta denegada vale para todos los clientes: no lleva «Para quién» ni va a la web.";
        public const string TOOLTIP_API_ANTERIOR =
            "La API a la que está conectado todavía no admite «Para quién» ni «En la web».";
    }

    /// <summary>Una opción de los desplegables de filtro y de «Para las seleccionadas». -1 = «Todas» o «No cambiar».</summary>
    public class OpcionPublicoOferta
    {
        public const int NINGUNA = -1;
        public int Valor { get; set; }
        public string Texto { get; set; }
    }

    /// <summary>Lo que comparten las filas de ofertas de producto y de familia para «Para quién» y «En la web».</summary>
    public interface IOfertaConPublico
    {
        int NOrden { get; }
        bool HaCambiado { get; set; }
        bool Denegar { get; }
        PublicoOferta Publico { get; }
        /// <summary>Cómo se nombra la fila en los mensajes («producto 45931 6+1»).</summary>
        string Descripcion { get; }
    }

    /// <summary>
    /// «Para quién» y «En la web» de UNA oferta N+M (producto o familia): la misma regla para las dos rejillas.
    ///
    /// - Para marcar «En la web» hay que haber elegido antes «Para quién» (la API da 400 si no).
    /// - Quitar «Para quién» o marcar «Denegar» desmarca la web; con «Denegar» las dos quedan desactivadas.
    /// - Solo se manda lo que el usuario ha cambiado respecto a lo guardado: lo demás va a null («no tocar»), así que
    ///   abrir una oferta y guardar otra columna no cambia nada de esto.
    /// - Con una API anterior (el GET no trae «En la web») las columnas quedan desactivadas y no se manda nada.
    /// </summary>
    public class PublicoOferta : ObservableObject
    {
        public const byte SIN_ELEGIR = 0;
        public const byte SOLO_PROFESIONALES = 1;
        public const byte PROFESIONALES_Y_PUBLICO = 2;

        private byte _destinatariosGuardado;
        private bool _enLaWebGuardado;

        /// <summary>Lo avisa cada cambio hecho por el usuario (no al cargar desde el servidor).</summary>
        public event Action Cambiado;

        /// <summary>Lo que ha llegado del servidor. enLaWeb null = la API no conoce estos campos.</summary>
        public void Cargar(byte? destinatarios, bool? enLaWeb, bool denegar)
        {
            _disponible = enLaWeb.HasValue;
            _denegar = denegar;
            _destinatariosGuardado = Normalizar(destinatarios);
            _enLaWebGuardado = enLaWeb ?? false;
            _destinatarios = _destinatariosGuardado;
            _enLaWeb = _enLaWebGuardado;
            AvisarTodo();
        }

        /// <summary>Una oferta nueva: sin elegir y fuera de la web; disponible si la API conectada lo admite.</summary>
        public void Nueva(bool apiLoAdmite)
        {
            Cargar(null, apiLoAdmite ? false : (bool?)null, _denegar);
        }

        private bool _disponible;
        /// <summary>Si la API conectada admite «Para quién» y «En la web».</summary>
        public bool Disponible => _disponible;

        private bool _denegar;
        /// <summary>Lo pone la fila con su «Denegar». Marcarla quita «Para quién» y la web.</summary>
        public bool Denegar
        {
            get => _denegar;
            set
            {
                if (_denegar == value) return;
                _denegar = value;
                if (value)
                {
                    PonerDestinatarios(SIN_ELEGIR);
                    PonerEnLaWeb(false);
                }
                AvisarTodo();
            }
        }

        private byte _destinatarios;
        /// <summary>Para el desplegable: 0 = «Todos (sin elegir)», 1 = solo profesionales, 2 = profesionales y público.</summary>
        public byte Destinatarios
        {
            get => _destinatarios;
            set
            {
                if (!PuedeElegirDestinatarios) return;
                if (value > PROFESIONALES_Y_PUBLICO) return;
                PonerDestinatarios(value);
                if (value == SIN_ELEGIR)
                {
                    PonerEnLaWeb(false);
                }
                AvisarTodo();
            }
        }

        private bool _enLaWeb;
        public bool EnLaWeb
        {
            get => _enLaWeb;
            set
            {
                if (value && !PuedeMarcarEnLaWeb)
                {
                    // La casilla se quedaría marcada en pantalla aunque no se guarde: se le vuelve a decir que no.
                    OnPropertyChanged(nameof(EnLaWeb));
                    return;
                }
                if (!value && !Disponible) return;
                PonerEnLaWeb(value);
                AvisarTodo();
            }
        }

        public bool PuedeElegirDestinatarios => Disponible && !Denegar;
        public bool PuedeMarcarEnLaWeb => Disponible && !Denegar && Destinatarios != SIN_ELEGIR;

        public string TooltipDestinatarios =>
            !Disponible ? TextosPublicoOferta.TOOLTIP_API_ANTERIOR
            : Denegar ? TextosPublicoOferta.TOOLTIP_DENEGADA
            : TextosPublicoOferta.TOOLTIP_DESTINATARIOS;

        public string TooltipEnLaWeb =>
            !Disponible ? TextosPublicoOferta.TOOLTIP_API_ANTERIOR
            : Denegar ? TextosPublicoOferta.TOOLTIP_DENEGADA
            : Destinatarios == SIN_ELEGIR ? TextosPublicoOferta.TOOLTIP_WEB_SIN_DESTINATARIOS
            : TextosPublicoOferta.TOOLTIP_EN_LA_WEB;

        /// <summary>Lo que se manda en el POST/PUT: null si no ha cambiado (no tocar); 0 si se ha quitado.</summary>
        public byte? DestinatariosParaEnviar =>
            !Disponible || Destinatarios == _destinatariosGuardado ? (byte?)null : Destinatarios;

        /// <summary>Lo que se manda en el POST/PUT: null si no ha cambiado (no tocar).</summary>
        public bool? EnLaWebParaEnviar =>
            !Disponible || EnLaWeb == _enLaWebGuardado ? (bool?)null : EnLaWeb;

        /// <summary>Si hay algo de esto pendiente de guardar.</summary>
        public bool TieneCambios => DestinatariosParaEnviar.HasValue || EnLaWebParaEnviar.HasValue;

        /// <summary>
        /// Error que la API daría con lo que hay en pantalla, para decirlo antes de mandarlo. null = nada que objetar.
        /// </summary>
        public string ErrorAntesDeGuardar()
        {
            if (!Disponible) return null;
            if (EnLaWeb && Destinatarios == SIN_ELEGIR) return TextosPublicoOferta.TOOLTIP_WEB_SIN_DESTINATARIOS;
            if (Denegar && (EnLaWeb || Destinatarios != SIN_ELEGIR)) return TextosPublicoOferta.TOOLTIP_DENEGADA;
            return null;
        }

        /// <summary>Para deshacer un cambio en bloque que la API no ha aceptado.</summary>
        internal (byte destinatarios, bool enLaWeb) Instantanea() => (_destinatarios, _enLaWeb);

        internal void Restaurar((byte destinatarios, bool enLaWeb) instantanea)
        {
            _destinatarios = instantanea.destinatarios;
            _enLaWeb = instantanea.enLaWeb;
            AvisarTodo(avisarCambio: false);
        }

        /// <summary>El texto de un valor de «Para quién», para los mensajes.</summary>
        public static string Texto(byte destinatarios) => destinatarios switch
        {
            SOLO_PROFESIONALES => TextosPublicoOferta.SOLO_PROFESIONALES,
            PROFESIONALES_Y_PUBLICO => TextosPublicoOferta.PROFESIONALES_Y_PUBLICO,
            _ => TextosPublicoOferta.SIN_ELEGIR
        };

        private static byte Normalizar(byte? destinatarios) =>
            destinatarios == SOLO_PROFESIONALES || destinatarios == PROFESIONALES_Y_PUBLICO ? destinatarios.Value : SIN_ELEGIR;

        private bool _cambioPendiente;

        private void PonerDestinatarios(byte valor)
        {
            if (_destinatarios == valor) return;
            _destinatarios = valor;
            _cambioPendiente = true;
        }

        private void PonerEnLaWeb(bool valor)
        {
            if (_enLaWeb == valor) return;
            _enLaWeb = valor;
            _cambioPendiente = true;
        }

        private void AvisarTodo(bool avisarCambio = true)
        {
            OnPropertyChanged(nameof(Disponible));
            OnPropertyChanged(nameof(Denegar));
            OnPropertyChanged(nameof(Destinatarios));
            OnPropertyChanged(nameof(EnLaWeb));
            OnPropertyChanged(nameof(PuedeElegirDestinatarios));
            OnPropertyChanged(nameof(PuedeMarcarEnLaWeb));
            OnPropertyChanged(nameof(TooltipDestinatarios));
            OnPropertyChanged(nameof(TooltipEnLaWeb));
            bool habiaCambio = _cambioPendiente;
            _cambioPendiente = false;
            if (avisarCambio && habiaCambio)
            {
                Cambiado?.Invoke();
            }
        }
    }

    /// <summary>
    /// Filtro y «Para las seleccionadas» de «Para quién» y «En la web» de una rejilla (producto o familia).
    /// </summary>
    public class ControlesPublicoRejilla : ObservableObject
    {
        /// <summary>Lo avisa al cambiar cualquiera de los dos filtros.</summary>
        public event Action FiltroCambiado;

        private int _filtroDestinatarios = OpcionPublicoOferta.NINGUNA;
        public int FiltroDestinatarios
        {
            get => _filtroDestinatarios;
            set { if (SetProperty(ref _filtroDestinatarios, value)) FiltroCambiado?.Invoke(); }
        }

        private int _filtroEnLaWeb = OpcionPublicoOferta.NINGUNA;
        public int FiltroEnLaWeb
        {
            get => _filtroEnLaWeb;
            set { if (SetProperty(ref _filtroEnLaWeb, value)) FiltroCambiado?.Invoke(); }
        }

        public bool HayFiltro => FiltroDestinatarios != OpcionPublicoOferta.NINGUNA || FiltroEnLaWeb != OpcionPublicoOferta.NINGUNA;

        public bool Coincide(PublicoOferta publico)
        {
            if (publico == null) return true;
            if (FiltroDestinatarios != OpcionPublicoOferta.NINGUNA && publico.Destinatarios != FiltroDestinatarios) return false;
            if (FiltroEnLaWeb != OpcionPublicoOferta.NINGUNA && (publico.EnLaWeb ? 1 : 0) != FiltroEnLaWeb) return false;
            return true;
        }

        private int _bloqueDestinatarios = OpcionPublicoOferta.NINGUNA;
        /// <summary>«Para quién» a poner en las filas seleccionadas; -1 = no cambiar.</summary>
        public int BloqueDestinatarios
        {
            get => _bloqueDestinatarios;
            set => SetProperty(ref _bloqueDestinatarios, value);
        }

        private int _bloqueEnLaWeb = OpcionPublicoOferta.NINGUNA;
        /// <summary>«En la web» a poner en las filas seleccionadas; -1 = no cambiar, 1 = sí, 0 = no.</summary>
        public int BloqueEnLaWeb
        {
            get => _bloqueEnLaWeb;
            set => SetProperty(ref _bloqueEnLaWeb, value);
        }

        public static List<OpcionPublicoOferta> OpcionesFiltroDestinatarios { get; } = new List<OpcionPublicoOferta>
        {
            new OpcionPublicoOferta { Valor = OpcionPublicoOferta.NINGUNA, Texto = "Todas" },
            new OpcionPublicoOferta { Valor = PublicoOferta.SIN_ELEGIR, Texto = TextosPublicoOferta.SIN_ELEGIR },
            new OpcionPublicoOferta { Valor = PublicoOferta.SOLO_PROFESIONALES, Texto = TextosPublicoOferta.SOLO_PROFESIONALES },
            new OpcionPublicoOferta { Valor = PublicoOferta.PROFESIONALES_Y_PUBLICO, Texto = TextosPublicoOferta.PROFESIONALES_Y_PUBLICO }
        };

        public static List<OpcionPublicoOferta> OpcionesFiltroEnLaWeb { get; } = new List<OpcionPublicoOferta>
        {
            new OpcionPublicoOferta { Valor = OpcionPublicoOferta.NINGUNA, Texto = "Todas" },
            new OpcionPublicoOferta { Valor = 1, Texto = "En la web" },
            new OpcionPublicoOferta { Valor = 0, Texto = "Fuera de la web" }
        };

        public static List<OpcionPublicoOferta> OpcionesBloqueDestinatarios { get; } = new List<OpcionPublicoOferta>
        {
            new OpcionPublicoOferta { Valor = OpcionPublicoOferta.NINGUNA, Texto = "No cambiar" },
            new OpcionPublicoOferta { Valor = PublicoOferta.SIN_ELEGIR, Texto = TextosPublicoOferta.SIN_ELEGIR },
            new OpcionPublicoOferta { Valor = PublicoOferta.SOLO_PROFESIONALES, Texto = TextosPublicoOferta.SOLO_PROFESIONALES },
            new OpcionPublicoOferta { Valor = PublicoOferta.PROFESIONALES_Y_PUBLICO, Texto = TextosPublicoOferta.PROFESIONALES_Y_PUBLICO }
        };

        public static List<OpcionPublicoOferta> OpcionesBloqueEnLaWeb { get; } = new List<OpcionPublicoOferta>
        {
            new OpcionPublicoOferta { Valor = OpcionPublicoOferta.NINGUNA, Texto = "No cambiar" },
            new OpcionPublicoOferta { Valor = 1, Texto = "Sí" },
            new OpcionPublicoOferta { Valor = 0, Texto = "No" }
        };
    }
}
