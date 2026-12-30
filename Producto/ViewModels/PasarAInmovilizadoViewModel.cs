using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Nesto.Modules.Producto.ViewModels
{
    /// <summary>Si se alquila y para cuánto: decide el grupo de amortización que propone la API.</summary>
    public class DuracionAlquiler
    {
        public DuracionAlquiler(int? meses, string texto)
        {
            Meses = meses;
            Texto = texto;
        }

        public int? Meses { get; }
        public string Texto { get; }
    }

    /// <summary>
    /// NestoAPI#913 (Carlos 30/12/26): pestaña «Pasar a inmovilizado» de la ventana de Alquileres (Administración, Dirección e Informática).
    /// Vale para cualquier aparato con número de serie, se alquile o no. Producto → serie de la lista (o a mano) → almacén del que sale → grupo propuesto → «Ver qué se hará» (el ensayo de la API) → «Crear». Todo lo decide la API;
    /// aquí solo se elige y se enseña. Si se cambia algo después de verlo, hay que volver a verlo.
    /// </summary>
    public class PasarAInmovilizadoViewModel : ObservableObject
    {
        internal const string SERIE_NO_CONOCIDA = "SERIE_NO_CONOCIDA";

        private readonly IServicioAparatos _servicio;
        private readonly IServicioDialogos _dialogos;
        private int _testigoProducto;
        private int _testigoGrupos;
        private bool _gruposLeidos;
        private bool _serieConfirmada;

        public PasarAInmovilizadoViewModel(IServicioAparatos servicio, IServicioDialogos dialogos)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            BuscarCommand = new AsyncRelayCommand(() => BuscarAsync(null), () => !EstaOcupado && !string.IsNullOrWhiteSpace(Producto));
            VerCommand = new AsyncRelayCommand(VerAsync, () => !EstaOcupado && !string.IsNullOrWhiteSpace(NumeroSerie) && Almacenes.Count > 0);
            CrearCommand = new AsyncRelayCommand(CrearAsync, () => !EstaOcupado && Previo?.SePuedeCrear == true);
            _duracion = Duraciones[0];
        }

        public IAsyncRelayCommand BuscarCommand { get; }
        public IAsyncRelayCommand VerCommand { get; }
        public IAsyncRelayCommand CrearCommand { get; }

        /// <summary>Lo pone la ventana: el registro enlazado (si lo hay) y el número creado.</summary>
        public Action<int?, string> AlCrear { get; set; }

        public List<DuracionAlquiler> Duraciones { get; } = new List<DuracionAlquiler>
        {
            new DuracionAlquiler(null, "No, o a otro plazo"),
            new DuracionAlquiler(12, "A 12 meses"),
            new DuracionAlquiler(24, "A 24 meses")
        };

        private string _producto;
        public string Producto
        {
            get => _producto;
            set
            {
                if (SetProperty(ref _producto, value))
                {
                    // Otra referencia: lo que se ve ya no es suyo
                    _testigoProducto++;
                    VaciarProducto();
                    Avisar();
                }
            }
        }

        private string _nombre;
        public string Nombre { get => _nombre; private set => SetProperty(ref _nombre, value); }

        private List<SerieCandidata> _series = new List<SerieCandidata>();
        public List<SerieCandidata> Series { get => _series; private set => SetProperty(ref _series, value); }

        private SerieCandidata _serie;
        /// <summary>La de la lista; al elegirla se escribe en <see cref="NumeroSerie"/>.</summary>
        public SerieCandidata Serie
        {
            get => _serie;
            set
            {
                if (!SetProperty(ref _serie, value))
                {
                    return;
                }
                OnPropertyChanged(nameof(PistaAlmacen));
                if (value != null)
                {
                    NumeroSerie = value.NumeroSerie;
                }
            }
        }

        private string _numeroSerie;
        public string NumeroSerie
        {
            get => _numeroSerie;
            set
            {
                if (Cambiar(ref _numeroSerie, value))
                {
                    _serieConfirmada = false;
                    if (Serie != null && !string.Equals(Serie.NumeroSerie?.Trim(), value?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        Serie = null;
                    }
                }
            }
        }

        private List<StockAltaInmovilizado> _almacenes = new List<StockAltaInmovilizado>();
        public List<StockAltaInmovilizado> Almacenes { get => _almacenes; private set => SetProperty(ref _almacenes, value); }

        /// <summary>El stock no se lleva por serie: dónde entró orienta, pero puede haberse movido y el almacén lo elige la persona.</summary>
        public string PistaAlmacen => Almacenes.Count > 1 && !string.IsNullOrWhiteSpace(Serie?.AlmacenEntrada)
            ? $"Esta serie entró en {Serie.AlmacenEntrada.Trim()}: compruebe dónde está ahora."
            : null;

        private StockAltaInmovilizado _almacen;
        /// <summary>De dónde sale. Solo viene elegido si no hay otro.</summary>
        public StockAltaInmovilizado Almacen
        {
            get => _almacen;
            set
            {
                if (Cambiar(ref _almacen, value))
                {
                    OnPropertyChanged(nameof(Huecos));
                    OnPropertyChanged(nameof(PideHueco));
                    // Con uno solo no hay nada que elegir; con varios, que lo elija la persona
                    Hueco = Huecos.Count == 1 ? Huecos[0] : null;
                    Delegacion = value == null ? null : Delegaciones.FirstOrDefault(d => Mismo(d.Codigo, value.Almacen));
                }
            }
        }

        public List<HuecoInmovilizado> Huecos => Almacen?.Huecos ?? new List<HuecoInmovilizado>();
        public bool PideHueco => Huecos.Count > 0;

        private HuecoInmovilizado _hueco;
        public HuecoInmovilizado Hueco { get => _hueco; set => Cambiar(ref _hueco, value); }

        private DuracionAlquiler _duracion;
        public DuracionAlquiler Duracion
        {
            get => _duracion;
            set
            {
                if (value != null && Cambiar(ref _duracion, value) && _gruposLeidos)
                {
                    _ = LeerGruposAsync();
                }
            }
        }

        private List<GrupoInmovilizado> _grupos = new List<GrupoInmovilizado>();
        public List<GrupoInmovilizado> Grupos { get => _grupos; private set => SetProperty(ref _grupos, value); }

        private GrupoInmovilizado _grupo;
        public GrupoInmovilizado Grupo { get => _grupo; set => Cambiar(ref _grupo, value); }

        private string _motivoGrupo;
        public string MotivoGrupo { get => _motivoGrupo; private set => SetProperty(ref _motivoGrupo, value); }

        private List<CodigoAltaInmovilizado> _centrosCoste = new List<CodigoAltaInmovilizado>();
        public List<CodigoAltaInmovilizado> CentrosCoste { get => _centrosCoste; private set => SetProperty(ref _centrosCoste, value); }

        private string _centroCostePropuesto;
        private CodigoAltaInmovilizado _centroCoste;
        public CodigoAltaInmovilizado CentroCoste { get => _centroCoste; set => Cambiar(ref _centroCoste, value); }

        private List<CodigoAltaInmovilizado> _delegaciones = new List<CodigoAltaInmovilizado>();
        public List<CodigoAltaInmovilizado> Delegaciones { get => _delegaciones; private set => SetProperty(ref _delegaciones, value); }

        private CodigoAltaInmovilizado _delegacion;
        /// <summary>Se propone la del almacén al elegirlo; se puede cambiar.</summary>
        public CodigoAltaInmovilizado Delegacion { get => _delegacion; set => Cambiar(ref _delegacion, value); }

        private ResultadoAltaInmovilizado _previo;
        /// <summary>El último ensayo, mientras no se cambie nada.</summary>
        public ResultadoAltaInmovilizado Previo
        {
            get => _previo;
            private set
            {
                if (SetProperty(ref _previo, value))
                {
                    OnPropertyChanged(nameof(HayPrevio));
                    Avisar();
                }
            }
        }

        public bool HayPrevio => Previo != null;

        private string _mensaje;
        public string Mensaje { get => _mensaje; private set => SetProperty(ref _mensaje, value); }

        private bool _estaOcupado;
        public bool EstaOcupado
        {
            get => _estaOcupado;
            private set
            {
                if (SetProperty(ref _estaOcupado, value))
                {
                    OnPropertyChanged(nameof(SePuedeEditar));
                    Avisar();
                }
            }
        }

        public bool SePuedeEditar => !EstaOcupado;

        private void Avisar()
        {
            BuscarCommand.NotifyCanExecuteChanged();
            VerCommand.NotifyCanExecuteChanged();
            CrearCommand.NotifyCanExecuteChanged();
        }

        private bool Cambiar<T>(ref T campo, T valor, [CallerMemberName] string propiedad = null)
        {
            if (!SetProperty(ref campo, valor, propiedad))
            {
                return false;
            }
            Previo = null;
            Avisar();
            return true;
        }

        private void VaciarProducto()
        {
            Nombre = null;
            Series = new List<SerieCandidata>();
            Serie = null;
            NumeroSerie = null;
            Almacen = null;
            Almacenes = new List<StockAltaInmovilizado>();
            CentroCoste = CentrosCoste.FirstOrDefault(c => Mismo(c.Codigo, _centroCostePropuesto));
            Previo = null;
            Mensaje = null;
        }

        private static bool Mismo(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        /// <summary>Si la persona puede. Nunca lanza: si no se sabe (una API anterior), no.</summary>
        public async Task<bool> ComprobarPermisoAsync()
        {
            try
            {
                return await _servicio.PuedeCrearInmovilizado();
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Al abrir la pestaña: con el aparato de la fila elegida, salvo que ya se esté con ese producto.</summary>
        public async Task AbrirAsync(string producto, string numeroSerie, int? cuotas)
        {
            if (!_gruposLeidos)
            {
                await LeerGruposAsync();
            }
            string referencia = producto?.Trim();
            if (EstaOcupado || string.IsNullOrEmpty(referencia) || string.Equals(referencia, Producto?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            Producto = referencia;
            Duracion = Duraciones.FirstOrDefault(d => d.Meses.HasValue && d.Meses == cuotas) ?? Duraciones[0];
            await BuscarAsync(numeroSerie);
        }

        private async Task BuscarAsync(string serieDeLaFila)
        {
            int testigo = ++_testigoProducto;
            VaciarProducto();
            EstaOcupado = true;
            Mensaje = $"Buscando las series del {Producto?.Trim()}…";
            try
            {
                if (!_gruposLeidos)
                {
                    await LeerGruposAsync();
                }
                CandidatosInmovilizado candidatos = await _servicio.LeerCandidatosInmovilizado(Producto);
                if (testigo != _testigoProducto)
                {
                    return;
                }
                Nombre = candidatos.Nombre?.Trim();
                Series = candidatos.Series ?? new List<SerieCandidata>();
                Almacenes = (candidatos.Stock ?? new List<StockAltaInmovilizado>()).Where(a => a.Cantidad > 0).ToList();
                Almacen = Almacenes.Count == 1 ? Almacenes[0] : null;
                // Solo si es una de las que se pueden elegir: nunca se da por buena la del registro sin más
                Serie = Series.FirstOrDefault(s => string.Equals(s.NumeroSerie?.Trim(), serieDeLaFila?.Trim(), StringComparison.OrdinalIgnoreCase));
                Mensaje = string.Join(" ", candidatos.Avisos ?? new List<string>());
            }
            catch (Exception ex)
            {
                if (testigo == _testigoProducto)
                {
                    Mensaje = $"No se han podido leer las series: {ex.Message}";
                }
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        private async Task LeerGruposAsync()
        {
            int testigo = ++_testigoGrupos;
            try
            {
                GruposAltaInmovilizado leidos = await _servicio.LeerGruposInmovilizado(Duracion?.Meses);
                if (testigo != _testigoGrupos || leidos == null)
                {
                    return;
                }
                Grupos = leidos.Grupos ?? new List<GrupoInmovilizado>();
                Grupo = Grupos.FirstOrDefault(g => g.Numero == leidos.GrupoPropuesto);
                MotivoGrupo = leidos.Motivo;
                if (!_gruposLeidos)
                {
                    CentrosCoste = leidos.CentrosCoste ?? new List<CodigoAltaInmovilizado>();
                    Delegaciones = leidos.Delegaciones ?? new List<CodigoAltaInmovilizado>();
                    _centroCostePropuesto = leidos.CentroCostePropuesto;
                    CentroCoste = CentrosCoste.FirstOrDefault(c => Mismo(c.Codigo, _centroCostePropuesto));
                    _gruposLeidos = true;
                }
            }
            catch (Exception ex)
            {
                if (testigo == _testigoGrupos)
                {
                    // El grupo de antes ya no es el de estos meses
                    Grupo = null;
                    MotivoGrupo = $"No se han podido leer los grupos de amortización: {ex.Message}";
                }
            }
        }

        internal PeticionAltaInmovilizado Peticion() => new PeticionAltaInmovilizado
        {
            Producto = Producto?.Trim(),
            NumeroSerie = NumeroSerie?.Trim(),
            Almacen = Almacen?.Almacen,
            Grupo = Grupo?.Numero,
            Meses = Duracion?.Meses,
            Delegacion = Delegacion?.Codigo,
            CentroCoste = CentroCoste?.Codigo,
            Pasillo = Hueco?.Pasillo,
            Fila = Hueco?.Fila,
            Columna = Hueco?.Columna,
            Registro = Serie?.Registro,
            ConfirmarSerieNoConocida = _serieConfirmada
        };

        private async Task VerAsync()
        {
            if (Almacen == null)
            {
                Mensaje = "Elija de qué almacén sale el aparato.";
                return;
            }
            if (Grupo == null)
            {
                Mensaje = "Elija el grupo de amortización.";
                return;
            }
            EstaOcupado = true;
            Previo = null;
            Mensaje = "Comprobando…";
            try
            {
                Previo = await _servicio.CrearInmovilizado(Peticion(), true);
                Mensaje = null;
            }
            catch (AparatosApiException ex) when (ex.Codigo == SERIE_NO_CONOCIDA && !_serieConfirmada)
            {
                Mensaje = ex.Message;
                if (_dialogos.ShowConfirmationAnswer("Serie que no consta", ex.Message + "\n\n¿Ha leído usted este número en el aparato y quiere seguir?", true))
                {
                    _serieConfirmada = true;
                    await RepetirConLaSerieConfirmadaAsync();
                }
            }
            catch (Exception ex)
            {
                Mensaje = ex.Message;
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        private async Task RepetirConLaSerieConfirmadaAsync()
        {
            try
            {
                Previo = await _servicio.CrearInmovilizado(Peticion(), true);
                Mensaje = null;
            }
            catch (Exception ex)
            {
                Mensaje = ex.Message;
            }
        }

        private async Task CrearAsync()
        {
            string pregunta = $"Se creará el inmovilizado «{Previo.Descripcion}» y se dará de baja una unidad del stock. No se puede deshacer desde aquí.\n\n¿Lo crea?";
            if (!_dialogos.ShowConfirmationAnswer("Pasar a inmovilizado", pregunta, true))
            {
                return;
            }
            EstaOcupado = true;
            Mensaje = "Creando el inmovilizado…";
            try
            {
                ResultadoAltaInmovilizado creado = await _servicio.CrearInmovilizado(Peticion(), false);
                string hecho = $"Creado el inmovilizado {creado.Codigo}: {creado.Descripcion}."
                    + (creado.Registro.HasValue ? $" Enlazado con el registro {creado.Registro} de Alquileres." : " No se ha enlazado con ningún registro de Alquileres.");
                AlCrear?.Invoke(creado.Registro, creado.Inmovilizado);
                // Lo creado ya no se puede volver a elegir
                await BuscarAsync(null);
                Mensaje = hecho;
            }
            catch (AparatosApiException ex)
            {
                Previo = null;
                Mensaje = ex.Message;
            }
            catch (Exception ex)
            {
                // Sin respuesta (red, tiempo): puede haberse creado. Repetirlo no lo duplica: la API ya encontraría la serie en él
                Previo = null;
                Mensaje = $"No se sabe si se ha creado: {ex.Message} Vuelva a buscar el producto: si la serie ya no sale en la lista, está creado.";
            }
            finally
            {
                EstaOcupado = false;
            }
        }
    }
}
