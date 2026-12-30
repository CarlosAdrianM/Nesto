using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace Nesto.Infrastructure.Models.Alquileres
{
    /// <summary>
    /// Cabecera de alquiler (tabla CabAlquileres) editable en el grid principal de Alquileres.
    /// Nesto#340 Fase 1C.3: sustituye la entidad EF CabAlquileres del cliente. Las propiedades
    /// conservan los nombres con acentos/ñ que usa la vista (Número, FechaSeñal, ...) y se mapean
    /// con [JsonProperty] a los nombres ASCII del DTO de la API. Implementa INotifyPropertyChanged
    /// para que la edición TwoWay marque cambios pendientes (sustituye el ChangeTracker de EF).
    /// Los campos *Cliente son de solo lectura (etiqueta del pedido) y la API los ignora al guardar.
    /// </summary>
    public class AlquilerModel : INotifyPropertyChanged
    {
        // Clave / identidad
        public string Empresa { get; set; }

        [JsonProperty("Numero")]
        public int Número { get => _numero; set => SetProperty(ref _numero, value); }
        private int _numero;

        // Campos editables
        public string Cliente { get => _cliente; set => SetProperty(ref _cliente, value); }
        private string _cliente;

        public string Contacto { get => _contacto; set => SetProperty(ref _contacto, value); }
        private string _contacto;

        public string Producto { get => _producto; set => SetProperty(ref _producto, value); }
        private string _producto;

        public string Inmovilizado { get => _inmovilizado; set => SetProperty(ref _inmovilizado, value); }
        private string _inmovilizado;

        public int? Cuotas { get => _cuotas; set => SetProperty(ref _cuotas, value); }
        private int? _cuotas;

        public DateTime? FechaEntrega { get => _fechaEntrega; set => SetProperty(ref _fechaEntrega, value); }
        private DateTime? _fechaEntrega;

        [JsonProperty("FechaSenal")]
        public DateTime? FechaSeñal { get => _fechaSenal; set => SetProperty(ref _fechaSenal, value); }
        private DateTime? _fechaSenal;

        [JsonProperty("ImporteSenal")]
        public decimal? ImporteSeñal { get => _importeSenal; set => SetProperty(ref _importeSenal, value); }
        private decimal? _importeSenal;

        public string NumeroSerie { get => _numeroSerie; set => SetProperty(ref _numeroSerie, value); }
        private string _numeroSerie;

        [JsonProperty("SenalComisiona")]
        public bool? SeñalComisiona { get => _senalComisiona; set => SetProperty(ref _senalComisiona, value); }
        private bool? _senalComisiona;

        [JsonProperty("Indemnizacion")]
        public decimal? Indemnización { get => _indemnizacion; set => SetProperty(ref _indemnizacion, value); }
        private decimal? _indemnizacion;

        public decimal? Importe { get => _importe; set => SetProperty(ref _importe, value); }
        private decimal? _importe;

        public int? CabPedidoVta { get => _cabPedidoVta; set => SetProperty(ref _cabPedidoVta, value); }
        private int? _cabPedidoVta;

        public string RutaContrato { get => _rutaContrato; set => SetProperty(ref _rutaContrato, value); }
        private string _rutaContrato;

        public string Comentarios { get => _comentarios; set => SetProperty(ref _comentarios, value); }
        private string _comentarios;

        // Solo lectura (display / etiquetas). La API los ignora al guardar.
        public string NombreProducto { get; set; }
        public string Familia { get; set; }
        public string NombreCliente { get; set; }
        public string DireccionCliente { get; set; }
        public string CodPostalCliente { get; set; }
        public string PoblacionCliente { get; set; }
        public string ProvinciaCliente { get; set; }
        /// <summary>NestoAPI#874: la Dirección 2 del contacto (piso, rótulo, nave), o null. Solo lectura.</summary>
        public string Direccion2Cliente { get; set; }
        public bool ShouldSerializeDireccion2Cliente() => false;

        /// <summary>
        /// NestoAPI#874: las tres líneas de dirección de la etiqueta del pedido (debajo del nombre). Sin Dirección 2: dirección, «CP
        /// población» y provincia, como siempre. Con ella: dirección, Dirección 2 y «CP población (provincia)» (la provincia, solo si no
        /// es la misma población), para que el rótulo o el piso lleguen sin mover el resto de la etiqueta.
        /// </summary>
        public static string[] LineasDireccionEtiqueta(string direccion, string direccion2, string codPostal, string poblacion, string provincia)
        {
            string cpPoblacion = $"{codPostal?.Trim()} {poblacion?.Trim()}".Trim();
            string prov = provincia?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(direccion2))
            {
                return new[] { direccion ?? string.Empty, cpPoblacion, prov };
            }
            bool provinciaAparte = prov.Length > 0 && !string.Equals(prov, poblacion?.Trim(), System.StringComparison.OrdinalIgnoreCase);
            return new[] { direccion ?? string.Empty, direccion2.Trim(), provinciaAparte ? $"{cpPoblacion} ({prov})" : cpPoblacion };
        }

        // Novedad 1181: solo lectura para la rejilla. Llegan de la API pero NO se mandan al guardar (ShouldSerialize).
        /// <summary>Nombre del equipo, de la ficha del producto.</summary>
        public string ProductoNombre { get; set; }
        public bool ShouldSerializeProductoNombre() => false;

        /// <summary>Nombre del cliente de la ficha (el del contacto o, si no casa, el del principal).</summary>
        public string ClienteNombre { get; set; }
        public bool ShouldSerializeClienteNombre() => false;

        /// <summary>Columna «Equipo» de la búsqueda por cliente: referencia y nombre («32242 CAVITACION ODÍN»).</summary>
        [JsonIgnore]
        public string Equipo => string.Join(" ", new[] { Producto?.Trim(), (ProductoNombre ?? NombreProducto)?.Trim() }
            .Where(t => !string.IsNullOrEmpty(t)));

        // NestoAPI#913 (30/12/26): lo que no cuadra de este registro. Se pinta en la rejilla; ni se guarda ni es un cambio del usuario.
        /// <summary>Columna «Aviso»: los motivos en corto; null si no hay ninguno.</summary>
        [JsonIgnore]
        public string Aviso { get; private set; }

        /// <summary>El texto de cada aviso, uno por línea (tooltip).</summary>
        [JsonIgnore]
        public string DetalleAviso { get; private set; }

        [JsonIgnore]
        public bool TieneAviso => !string.IsNullOrEmpty(Aviso);

        public void PonerAvisos(AvisosRegistroModel avisos)
        {
            Aviso = string.IsNullOrEmpty(avisos?.TextoCorto) ? null : avisos.TextoCorto;
            DetalleAviso = Aviso == null ? null : avisos.TextoCompleto;
            foreach (string propiedad in new[] { nameof(Aviso), nameof(DetalleAviso), nameof(TieneAviso) })
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propiedad));
            }
        }

        /// <summary>Si el cambio de esa propiedad es del usuario (hay que guardarlo) o solo de lo que se pinta.</summary>
        public static bool EsCambioDelRegistro(string propiedad)
            => propiedad != nameof(Aviso) && propiedad != nameof(DetalleAviso) && propiedad != nameof(TieneAviso);

        public event PropertyChangedEventHandler PropertyChanged;

        private void SetProperty<T>(ref T campo, T valor, [CallerMemberName] string propiedad = null)
        {
            if (Equals(campo, valor))
            {
                return;
            }
            campo = valor;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propiedad));
        }
    }
}
