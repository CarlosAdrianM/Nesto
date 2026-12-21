using CommunityToolkit.Mvvm.ComponentModel;
using Nesto.Infrastructure.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// NestoAPI#918 (club Oro y Platino, en vigor el 01/01/2027): lo que hace falta de GET api/Club/Clientes/{cliente}?empresa=
    /// (NivelClienteClubDTO) para la insignia de la ficha y de la plantilla. El resto de campos de la API no se usan aquí.
    /// </summary>
    public class NivelClubClienteDTO
    {
        public string Cliente { get; set; }
        /// <summary>Encendido (Club.Activo) y desde la fecha de entrada en vigor.</summary>
        public bool Vigente { get; set; }
        /// <summary>«Oro», «Platino» o vacío.</summary>
        public string Nivel { get; set; }
        /// <summary>Beneficios suspendidos (un impagado sin liquidar).</summary>
        public bool Suspendido { get; set; }
        /// <summary>El texto de usted de la API (por qué está suspendida, por ejemplo).</summary>
        public string Motivo { get; set; }
    }

    /// <summary>
    /// NestoAPI#918: LA REGLA (pura) de qué se pinta en la insignia del club. Solo con el club en vigor y un nivel Oro o Platino; en
    /// cualquier otro caso (apagado, antes de la fecha, sin nivel, sin respuesta) nada.
    /// </summary>
    public static class ReglaInsigniaClub
    {
        public const string PLATINO = "Platino";
        public const string ORO = "Oro";
        public const string SUFIJO_SUSPENDIDO = " · beneficios suspendidos";

        /// <summary>«Club Platino», «Club Oro», «Club Oro · beneficios suspendidos»; null si no hay nada que pintar.</summary>
        public static string Texto(NivelClubClienteDTO nivel)
        {
            string nombre = NombreNivel(nivel);
            if (nombre == null)
            {
                return null;
            }
            return "Club " + nombre + (nivel.Suspendido ? SUFIJO_SUSPENDIDO : string.Empty);
        }

        /// <summary>El tooltip de la insignia; null si no se pinta.</summary>
        public static string Ayuda(NivelClubClienteDTO nivel)
        {
            string nombre = NombreNivel(nivel);
            if (nombre == null)
            {
                return null;
            }
            if (nivel.Suspendido)
            {
                return string.IsNullOrWhiteSpace(nivel.Motivo)
                    ? $"Es del club Oro y Platino (nivel {nombre}), pero tiene los beneficios suspendidos por un impagado."
                    : nivel.Motivo.Trim();
            }
            return $"Es del club Oro y Platino, nivel {nombre}.";
        }

        /// <summary>Platino u Oro (como se enseña) si se pinta; null si no.</summary>
        private static string NombreNivel(NivelClubClienteDTO nivel)
        {
            if (nivel == null || !nivel.Vigente)
            {
                return null;
            }
            string texto = nivel.Nivel?.Trim();
            if (string.Equals(texto, PLATINO, StringComparison.OrdinalIgnoreCase))
            {
                return PLATINO;
            }
            if (string.Equals(texto, ORO, StringComparison.OrdinalIgnoreCase))
            {
                return ORO;
            }
            return null;
        }
    }

    /// <summary>
    /// NestoAPI#918: la insignia del club de la clienta que se está mirando, lista para enlazar (ficha del cliente y plantilla de
    /// venta). Pregunta a la API sin esperar; al cambiar de cliente se cancela lo anterior y se quita la insignia antes de preguntar.
    /// Si la API no contesta, tarda o falla, no se pinta nada y nunca se molesta al usuario.
    /// </summary>
    public class InsigniaClubVista : ObservableObject
    {
        private readonly IServicioNivelClubCliente _servicio;
        private CancellationTokenSource _cancelacion;
        private string _clave;

        public InsigniaClubVista(IServicioNivelClubCliente servicio)
        {
            _servicio = servicio;
        }

        private string _texto;
        public string Texto
        {
            get => _texto;
            private set
            {
                if (SetProperty(ref _texto, value))
                {
                    OnPropertyChanged(nameof(HayInsignia));
                }
            }
        }

        private string _ayuda;
        public string Ayuda
        {
            get => _ayuda;
            private set => SetProperty(ref _ayuda, value);
        }

        private bool _suspendido;
        /// <summary>Para pintarla en gris en vez de dorada.</summary>
        public bool Suspendido
        {
            get => _suspendido;
            private set => SetProperty(ref _suspendido, value);
        }

        public bool HayInsignia => !string.IsNullOrEmpty(Texto);

        /// <summary>
        /// Sin esperar: la llama el cambio de cliente. Con el mismo cliente que ya se ha preguntado, no vuelve a preguntar. Nunca lanza.
        /// </summary>
        public async void Cargar(string empresa, string cliente)
        {
            try
            {
                await CargarAsync(empresa, cliente).ConfigureAwait(true);
            }
            catch (Exception)
            {
                // Es una insignia: si algo falla, no se pinta
            }
        }

        public async Task CargarAsync(string empresa, string cliente)
        {
            string clave = Clave(empresa, cliente);
            if (clave != null && string.Equals(clave, _clave, StringComparison.Ordinal))
            {
                return;
            }
            Cancelar();
            _clave = clave;
            if (clave == null || _servicio == null)
            {
                return;
            }
            var cancelacion = new CancellationTokenSource();
            _cancelacion = cancelacion;
            NivelClubClienteDTO nivel;
            try
            {
                nivel = await _servicio.Leer(empresa, cliente, cancelacion.Token).ConfigureAwait(true);
            }
            catch (Exception)
            {
                nivel = null;
            }
            if (cancelacion.IsCancellationRequested || !ReferenceEquals(cancelacion, _cancelacion))
            {
                return; // mientras se preguntaba se ha cambiado de cliente (o se ha cerrado la pantalla)
            }
            Texto = ReglaInsigniaClub.Texto(nivel);
            Ayuda = ReglaInsigniaClub.Ayuda(nivel);
            Suspendido = Texto != null && nivel.Suspendido;
        }

        /// <summary>Cancela lo que esté preguntando y quita la insignia (al cambiar de cliente o al cerrar la pantalla).</summary>
        public void Cancelar()
        {
            CancellationTokenSource anterior = _cancelacion;
            _cancelacion = null;
            _clave = null;
            try
            {
                anterior?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // ya no hacía falta
            }
            Texto = null;
            Ayuda = null;
            Suspendido = false;
        }

        internal static string Clave(string empresa, string cliente)
            => string.IsNullOrWhiteSpace(cliente) ? null : (empresa?.Trim() ?? string.Empty) + "|" + cliente.Trim();
    }
}
