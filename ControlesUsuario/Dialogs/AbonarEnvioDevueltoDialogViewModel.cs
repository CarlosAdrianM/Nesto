using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Media;
using System.Text;
using System.Threading.Tasks;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// Circuito de devoluciones (NestoAPI, Carlos 02/12/26): una línea de lo que salió en el envío, en «Abonar lo que ha vuelto».
    /// «Vuelve» son las unidades que han vuelto en la caja (leídas con la pistola o puestas a mano), nunca más que <see cref="Tope"/>
    /// (lo que queda por abonar de esa línea). Molde: LineaCopiaElegible de «Copiar factura» por líneas (Nesto#638).
    /// </summary>
    public class LineaAbonoEscaneable : ObservableObject
    {
        private static readonly CultureInfo ES = CultureInfo.GetCultureInfo("es-ES");
        private readonly Action _alCambiar;
        private int _vuelve;
        private bool _noVendible;

        public LineaAbonoEscaneable(FacturaAbonarEnvioModel factura, LineaFacturaAbonarEnvioModel linea, Action alCambiar = null)
        {
            Linea = linea ?? throw new ArgumentNullException(nameof(linea));
            Factura = factura?.Factura?.Trim();
            FechaFactura = factura?.FechaFactura;
            _alCambiar = alCambiar;
        }

        public LineaFacturaAbonarEnvioModel Linea { get; }
        public string Factura { get; }
        public DateTime? FechaFactura { get; }

        /// <summary>La cabecera del grupo: «Factura NV26/001234 del 01/12/2026».</summary>
        public string TextoFactura => string.IsNullOrEmpty(Factura) ? "Sin factura"
            : FechaFactura.HasValue ? $"Factura {Factura} del {FechaFactura.Value.ToString("dd/MM/yyyy", ES)}" : $"Factura {Factura}";

        public int Pedido => Linea.Pedido;
        public int NumeroOrden => Linea.NumeroOrden;
        public string Producto => Linea.Producto?.Trim();
        public string Texto => Linea.Texto?.Trim();
        public bool EsCuentaContable => Linea.EsCuentaContable;
        public IReadOnlyList<string> CodigosBarras => (IReadOnlyList<string>)Linea.CodigosBarras ?? Array.Empty<string>();

        /// <summary>Lo facturado, en positivo.</summary>
        public int Facturadas => (int)Math.Abs(Linea.Cantidad);
        public decimal YaAbonadas => Linea.YaAbonada;

        /// <summary>Hasta dónde se puede sumar: lo que queda por abonar de la línea (entero, nunca negativo).</summary>
        public int Tope => (int)Math.Floor(Math.Max(0m, Linea.QuedanPorAbonar));

        public bool SePuedeAbonar => Tope > 0;

        /// <summary>Las unidades que han vuelto en la caja, entre 0 y <see cref="Tope"/>.</summary>
        public int Vuelve
        {
            get => _vuelve;
            set
            {
                int ajustada = Math.Min(Math.Max(0, value), Tope);
                if (SetProperty(ref _vuelve, ajustada))
                {
                    OnPropertyChanged(nameof(Importe));
                    OnPropertyChanged(nameof(AlTope));
                    _alCambiar?.Invoke();
                }
                else if (ajustada != value)
                {
                    OnPropertyChanged(nameof(Vuelve)); // la casilla vuelve a enseñar el tope
                }
            }
        }

        /// <summary>Ya han vuelto todas las unidades que se pueden abonar de esta línea.</summary>
        public bool AlTope => _vuelve >= Tope;

        /// <summary>Vuelve estropeado: queda escrito en el abono para regularizar el stock a mano.</summary>
        public bool NoVendible
        {
            get => _noVendible;
            set
            {
                if (SetProperty(ref _noVendible, value))
                {
                    _alCambiar?.Invoke();
                }
            }
        }

        /// <summary>La base imponible de lo que vuelve (proporcional a lo facturado), solo para orientar: el importe bueno lo da la API.</summary>
        public decimal Importe => Facturadas == 0 ? 0m
            : Math.Round(Math.Abs(Linea.BaseImponible) * _vuelve / Facturadas, 2, MidpointRounding.AwayFromZero);

        /// <summary>¿Es de esta línea lo leído? Uno de sus códigos de barras o, tecleada, la referencia del producto.</summary>
        public bool EsDeEstaLinea(string codigo)
        {
            string limpio = codigo?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return false;
            }
            return CodigosBarras.Any(c => string.Equals(c?.Trim(), limpio, StringComparison.Ordinal))
                || string.Equals(Producto, limpio, StringComparison.OrdinalIgnoreCase);
        }
    }

    public enum TipoLecturaAbono
    {
        /// <summary>Nada leído.</summary>
        Vacia,
        /// <summary>Se ha sumado una unidad a una línea.</summary>
        Sumada,
        /// <summary>El código no es de ninguna línea del envío.</summary>
        Desconocida,
        /// <summary>Es de una línea del envío, pero ya han vuelto todas sus unidades abonables.</summary>
        AlTope
    }

    /// <summary>Lo que ha pasado con una lectura.</summary>
    public class ResultadoLecturaAbono
    {
        public TipoLecturaAbono Tipo { get; set; }
        public LineaAbonoEscaneable Linea { get; set; }
        public string Mensaje { get; set; }
        public bool EsError => Tipo == TipoLecturaAbono.Desconocida || Tipo == TipoLecturaAbono.AlTope;
    }

    /// <summary>
    /// Circuito de devoluciones: LAS REGLAS (puras) de «Abonar lo que ha vuelto». Las de verdad (qué se puede abonar, no abonar dos
    /// veces, la caja) siguen en la API (ServicioAbonoEnvioDevuelto).
    /// </summary>
    public static class ReglasAbonoEscaneando
    {
        private static readonly CultureInfo ES = CultureInfo.GetCultureInfo("es-ES");

        /// <summary>
        /// Una lectura (lector = teclado + Intro): la primera línea de ese código (o de esa referencia) que aún no está al tope suma 1.
        /// Si el código no es de ninguna línea, o todas las suyas están al tope, lo dice sin tocar nada.
        /// </summary>
        public static ResultadoLecturaAbono Leer(IEnumerable<LineaAbonoEscaneable> lineas, string codigo)
        {
            string limpio = codigo?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return new ResultadoLecturaAbono { Tipo = TipoLecturaAbono.Vacia };
            }
            List<LineaAbonoEscaneable> suyas = (lineas ?? Enumerable.Empty<LineaAbonoEscaneable>()).Where(l => l != null && l.EsDeEstaLinea(limpio)).ToList();
            if (suyas.Count == 0)
            {
                return new ResultadoLecturaAbono
                {
                    Tipo = TipoLecturaAbono.Desconocida,
                    Mensaje = $"{limpio}: no es de ninguna línea de este envío. Compruebe que el producto es de esta caja."
                };
            }
            LineaAbonoEscaneable linea = suyas.FirstOrDefault(l => !l.AlTope);
            if (linea == null)
            {
                LineaAbonoEscaneable primera = suyas[0];
                int tope = suyas.Sum(l => l.Tope);
                return new ResultadoLecturaAbono
                {
                    Tipo = TipoLecturaAbono.AlTope,
                    Linea = primera,
                    Mensaje = tope == 0
                        ? $"{limpio}: {Nombre(primera)} ya está abonado entero; no se puede abonar más."
                        : $"{limpio}: de {Nombre(primera)} ya ha leído las {tope} {(tope == 1 ? "unidad" : "unidades")} que se pueden abonar; no se suma más."
                };
            }
            linea.Vuelve++;
            return new ResultadoLecturaAbono
            {
                Tipo = TipoLecturaAbono.Sumada,
                Linea = linea,
                Mensaje = $"{Nombre(linea)}: {linea.Vuelve} de {linea.Tope}."
            };
        }

        private static string Nombre(LineaAbonoEscaneable linea)
            => string.IsNullOrWhiteSpace(linea.Texto) ? linea.Producto : $"{linea.Producto} {linea.Texto}";

        /// <summary>«3 unidades de 2 líneas» (lo que va a abonar), o que aún no hay nada.</summary>
        public static string Contador(IEnumerable<LineaAbonoEscaneable> lineas)
        {
            List<LineaAbonoEscaneable> conAlgo = (lineas ?? Enumerable.Empty<LineaAbonoEscaneable>()).Where(l => l != null && l.Vuelve > 0).ToList();
            if (conAlgo.Count == 0)
            {
                return "Todavía no ha leído nada.";
            }
            int unidades = conAlgo.Sum(l => l.Vuelve);
            return $"{unidades} {(unidades == 1 ? "unidad" : "unidades")} de {conAlgo.Count} {(conAlgo.Count == 1 ? "línea" : "líneas")}";
        }

        /// <summary>
        /// La petición con lo que ha vuelto. La factura va siempre (la API la exige si hay varias); el pedido, solo si en esa factura el
        /// mismo Nº Orden está en más de un pedido (factura de fin de mes).
        /// </summary>
        public static AbonarEnvioPeticion Construir(IEnumerable<LineaAbonoEscaneable> lineas, bool ensayo, string motivo, bool forzar)
        {
            List<LineaAbonoEscaneable> todas = (lineas ?? Enumerable.Empty<LineaAbonoEscaneable>()).Where(l => l != null).ToList();
            var repetidos = new HashSet<(string, int)>(todas
                .GroupBy(l => (l.Factura ?? string.Empty, l.NumeroOrden))
                .Where(g => g.Select(l => l.Pedido).Distinct().Count() > 1)
                .Select(g => g.Key));
            return new AbonarEnvioPeticion
            {
                Ensayo = ensayo,
                Forzar = forzar,
                Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(),
                Lineas = todas.Where(l => l.Vuelve > 0).Select(l => new LineaAbonarEnvioPeticion
                {
                    Factura = l.Factura,
                    Pedido = repetidos.Contains((l.Factura ?? string.Empty, l.NumeroOrden)) ? l.Pedido : (int?)null,
                    NumeroOrden = l.NumeroOrden,
                    Cantidad = (short)l.Vuelve,
                    NoVendible = l.NoVendible
                }).ToList()
            };
        }

        private static string Euros(decimal importe) => importe.ToString("N2", ES) + " €";
        private static string Unidades(decimal cantidad) => cantidad.ToString("0.##", ES);

        /// <summary>Lo que dice el ensayo, para confirmar: las líneas, la base, el IVA (y el recargo) y el total, con los avisos.</summary>
        public static string ResumenEnsayo(AbonoEnvioResultadoModel ensayo)
        {
            var texto = new StringBuilder();
            if (ensayo == null)
            {
                return string.Empty;
            }
            texto.AppendLine($"Se hará la factura rectificativa del envío {ensayo.Envio} con:");
            foreach (LineaAbonoEnvioModel linea in ensayo.Lineas ?? new List<LineaAbonoEnvioModel>())
            {
                string noVendible = linea.NoVendible ? " (no vendible)" : string.Empty;
                texto.AppendLine($"  · {Unidades(linea.Cantidad)} × {linea.Producto?.Trim()} {linea.Texto?.Trim()}{noVendible}: {Euros(linea.Total)}");
            }
            texto.AppendLine();
            texto.AppendLine($"Base imponible: {Euros(ensayo.BaseImponible)}");
            texto.AppendLine($"IVA: {Euros(ensayo.ImporteIVA)}");
            if (ensayo.ImporteRE != 0m)
            {
                texto.AppendLine($"Recargo de equivalencia: {Euros(ensayo.ImporteRE)}");
            }
            texto.AppendLine($"TOTAL A ABONAR: {Euros(ensayo.Total)}");
            if (ensayo.Parcial)
            {
                texto.AppendLine("Es un abono PARCIAL: queda sin abonar parte de lo que salió en el envío.");
            }
            if (ensayo.DecisionApuntada)
            {
                texto.AppendLine("El envío estaba sin decidir: quedará apuntado «Abonar».");
            }
            if (ensayo.Forzado)
            {
                texto.AppendLine("No consta que la caja haya vuelto: el abono quedará apuntado como forzado.");
            }
            AnadirAvisos(texto, ensayo.Avisos);
            if (!string.IsNullOrWhiteSpace(ensayo.Mensaje))
            {
                texto.AppendLine().AppendLine(ensayo.Mensaje.Trim());
            }
            texto.AppendLine().Append("¿Hace la factura rectificativa?");
            return texto.ToString();
        }

        /// <summary>Lo que ha hecho el abono de verdad: la rectificativa de cada factura (o por qué no) y los avisos.</summary>
        public static string TextoResultado(AbonoEnvioResultadoModel resultado)
        {
            if (resultado == null)
            {
                return "Abono hecho.";
            }
            var texto = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(resultado.Mensaje))
            {
                texto.AppendLine(resultado.Mensaje.Trim());
            }
            foreach (AbonoFacturaEnvioModel abono in resultado.Abonos ?? new List<AbonoFacturaEnvioModel>())
            {
                if (abono.Exitoso)
                {
                    string rectificativa = string.IsNullOrWhiteSpace(abono.FacturaAbono)
                        ? $"pedido de abono {abono.PedidoAbono} (sin facturar todavía)"
                        : $"rectificativa {abono.FacturaAbono.Trim()}";
                    texto.AppendLine($"Factura {abono.FacturaOriginal?.Trim()}: {rectificativa}, {Unidades(abono.Unidades)} unidades, {Euros(abono.BaseImponible)} de base.");
                }
                else
                {
                    texto.AppendLine($"Factura {abono.FacturaOriginal?.Trim()}: NO se ha abonado. {abono.Mensaje?.Trim()}");
                }
            }
            texto.AppendLine($"Total abonado: {Euros(resultado.Total)}{(resultado.Parcial ? " (abono parcial)" : string.Empty)}.");
            AnadirAvisos(texto, resultado.Avisos);
            return texto.ToString().TrimEnd();
        }

        private static void AnadirAvisos(StringBuilder texto, List<string> avisos)
        {
            List<string> conTexto = (avisos ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
            if (conTexto.Count == 0)
            {
                return;
            }
            texto.AppendLine();
            foreach (string aviso in conTexto)
            {
                texto.AppendLine("ATENCIÓN: " + aviso.Trim());
            }
        }
    }

    /// <summary>
    /// Circuito de devoluciones (NestoAPI, Carlos 02/12/26): «Abonar lo que ha vuelto». Carga lo que salió en el envío y se puede abonar
    /// (GET api/EnviosAgencias/{id}/LineasParaAbonar), agrupado por factura; el cuadro de lectura suma 1 a «Vuelve» de la línea de cada
    /// código leído (hasta su tope) y, si no es de ninguna o ya está al tope, lo dice en rojo con un pitido, sin ventanas que roben el
    /// foco. «Abonar» pide primero el ENSAYO a la API (POST …/Abono con Ensayo) y enseña lo que se abonaría; con la confirmación, lo hace
    /// de verdad y enseña las rectificativas. La caja sin volver (409 CAJA_NO_HA_VUELTO): a Almacén y Dirección se les ofrece «Abonar
    /// igualmente» (Forzar). Los demás errores, con el Message de la API tal cual. Devuelve OK solo si se ha abonado (para refrescar).
    /// </summary>
    public class AbonarEnvioDevueltoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "AbonarEnvioDevueltoDialog";
        public const string PARAMETRO_ENVIO = "envio";
        public const string TITULO = "Abonar lo que ha vuelto";
        public const string TITULO_FORZAR = "Abonar igualmente";

        private readonly IServicioEnviosDevueltos _servicio;
        private readonly IServicioDialogos _dialogos;
        private readonly Func<bool> _puedeForzar;
        private readonly Action _pitar;
        private bool _forzar;

        public AbonarEnvioDevueltoDialogViewModel(IClienteApiFactory clienteApiFactory, IServicioDialogos dialogos, IConfiguracion configuracion)
            : this(new ServicioEnviosDevueltos(clienteApiFactory), dialogos,
                  () => configuracion != null && (configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)
                                                  || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)))
        {
        }

        /// <param name="puedeForzar">Almacén o Dirección: se les ofrece abonar sin que conste la caja (la API lo vuelve a comprobar).</param>
        /// <param name="pitar">El pitido de una lectura mala (en los tests, de mentira).</param>
        internal AbonarEnvioDevueltoDialogViewModel(IServicioEnviosDevueltos servicio, IServicioDialogos dialogos, Func<bool> puedeForzar, Action pitar = null)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
            _puedeForzar = puedeForzar ?? (() => false);
            _pitar = pitar ?? (() => SystemSounds.Hand.Play());
            Title = TITULO;
            LeerCommand = new RelayCommand(Leer);
            AbonarCommand = new AsyncRelayCommand(AbonarAsync, PuedeAbonar);
            CerrarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel), () => !EstaProcesando);
        }

        public int Envio { get; private set; }

        private LineasParaAbonarEnvioModel _datos;
        /// <summary>Lo que ha dado la API (null hasta que carga o si falla).</summary>
        public LineasParaAbonarEnvioModel Datos
        {
            get => _datos;
            private set
            {
                if (SetProperty(ref _datos, value))
                {
                    OnPropertyChanged(nameof(Cabecera));
                    OnPropertyChanged(nameof(Detalle));
                    OnPropertyChanged(nameof(Avisos));
                    OnPropertyChanged(nameof(HayAvisos));
                    OnPropertyChanged(nameof(HayVariasFacturas));
                }
            }
        }

        /// <summary>«Envío 251300 · pedido 925137 · 15191/0 PELUQUERÍA LA RUBIA».</summary>
        public string Cabecera
        {
            get
            {
                var partes = new List<string> { $"Envío {Envio}" };
                if (Datos?.Pedido != null)
                {
                    partes.Add($"pedido {Datos.Pedido}");
                }
                string cliente = Datos?.Cliente?.Trim();
                if (!string.IsNullOrEmpty(cliente) && !string.IsNullOrWhiteSpace(Datos.Contacto))
                {
                    cliente += "/" + Datos.Contacto.Trim();
                }
                string quien = string.Join(" ", new[] { cliente, Datos?.Nombre?.Trim() }.Where(t => !string.IsNullOrEmpty(t)));
                if (!string.IsNullOrEmpty(quien))
                {
                    partes.Add(quien);
                }
                return string.Join(" · ", partes);
            }
        }

        /// <summary>La caja, lo ya abonado y de dónde salen las líneas.</summary>
        public string Detalle
        {
            get
            {
                if (Datos == null)
                {
                    return null;
                }
                var partes = new List<string>
                {
                    Datos.HaVuelto
                        ? (Datos.FechaHaVuelto.HasValue ? $"La caja ha vuelto el {Datos.FechaHaVuelto.Value:dd/MM/yyyy HH:mm}." : "La caja ha vuelto.")
                        : "No consta que la caja haya vuelto: solo Almacén o Dirección pueden abonar sin ella."
                };
                if (Datos.AbonoHecho)
                {
                    List<string> facturas = (Datos.FacturasAbono ?? new List<string>()).Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList();
                    partes.Add(facturas.Count == 0 ? "Ya consta un abono de este envío." : $"Ya consta abonado con {string.Join(", ", facturas)}.");
                }
                if (Datos.Criterio == "Pedido")
                {
                    partes.Add("Sin dato de los pickings del envío: se ve todo lo servido del pedido.");
                }
                return string.Join(" ", partes);
            }
        }

        /// <summary>Los avisos de la API (y su Mensaje): albaranes sin facturar, otros envíos del pedido…</summary>
        public List<string> Avisos
        {
            get
            {
                var avisos = new List<string>();
                if (Datos == null)
                {
                    return avisos;
                }
                avisos.AddRange((Datos.Avisos ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()));
                if (!string.IsNullOrWhiteSpace(Datos.Mensaje))
                {
                    avisos.Add(Datos.Mensaje.Trim());
                }
                return avisos;
            }
        }

        public bool HayAvisos => Avisos.Count > 0;

        public bool HayVariasFacturas => (Datos?.Facturas?.Count ?? 0) > 1;

        private ObservableCollection<LineaAbonoEscaneable> _lineas = new ObservableCollection<LineaAbonoEscaneable>();
        public ObservableCollection<LineaAbonoEscaneable> Lineas
        {
            get => _lineas;
            private set => SetProperty(ref _lineas, value);
        }

        private string _lectura;
        /// <summary>El cuadro de lectura (lector = teclado + Intro).</summary>
        public string Lectura
        {
            get => _lectura;
            set => SetProperty(ref _lectura, value);
        }

        private string _mensajeLectura;
        public string MensajeLectura
        {
            get => _mensajeLectura;
            private set => SetProperty(ref _mensajeLectura, value);
        }

        private bool _lecturaConError;
        /// <summary>La última lectura no ha sumado nada: el mensaje va en rojo.</summary>
        public bool LecturaConError
        {
            get => _lecturaConError;
            private set => SetProperty(ref _lecturaConError, value);
        }

        private string _contador = ReglasAbonoEscaneando.Contador(null);
        /// <summary>«N unidades de M líneas».</summary>
        public string Contador
        {
            get => _contador;
            private set => SetProperty(ref _contador, value);
        }

        private string _motivo;
        /// <summary>Opcional: queda en el comentario del abono y en la historia del envío.</summary>
        public string Motivo
        {
            get => _motivo;
            set => SetProperty(ref _motivo, value);
        }

        private bool _estaProcesando;
        public bool EstaProcesando
        {
            get => _estaProcesando;
            private set
            {
                if (SetProperty(ref _estaProcesando, value))
                {
                    AbonarCommand.NotifyCanExecuteChanged();
                    CerrarCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private string _mensajeError;
        /// <summary>Lo que ha dicho la API al cargar o al abonar (su Message tal cual), en rojo.</summary>
        public string MensajeError
        {
            get => _mensajeError;
            private set
            {
                if (SetProperty(ref _mensajeError, value))
                {
                    OnPropertyChanged(nameof(HayError));
                }
            }
        }

        public bool HayError => !string.IsNullOrWhiteSpace(MensajeError);

        public RelayCommand LeerCommand { get; }
        public AsyncRelayCommand AbonarCommand { get; }
        public RelayCommand CerrarCommand { get; }

        public override bool CanCloseDialog() => !EstaProcesando;

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            Envio = parameters != null && parameters.ContainsKey(PARAMETRO_ENVIO) ? parameters.GetValue<int>(PARAMETRO_ENVIO) : 0;
            Title = $"{TITULO} (envío {Envio})";
            OnPropertyChanged(nameof(Cabecera));
            _ = CargarAsync();
        }

        /// <summary>GET …/LineasParaAbonar. Nunca lanza: el fallo queda en <see cref="MensajeError"/>.</summary>
        internal async Task CargarAsync()
        {
            if (Envio <= 0)
            {
                MensajeError = "No se sabe qué envío abonar.";
                return;
            }
            EstaProcesando = true;
            try
            {
                LineasParaAbonarEnvioModel datos = await _servicio.LeerLineasParaAbonar(Envio);
                Datos = datos;
                var lineas = new ObservableCollection<LineaAbonoEscaneable>();
                foreach (FacturaAbonarEnvioModel factura in datos?.Facturas ?? new List<FacturaAbonarEnvioModel>())
                {
                    foreach (LineaFacturaAbonarEnvioModel linea in factura?.Lineas ?? new List<LineaFacturaAbonarEnvioModel>())
                    {
                        if (linea != null)
                        {
                            lineas.Add(new LineaAbonoEscaneable(factura, linea, AlCambiarLineas));
                        }
                    }
                }
                Lineas = lineas;
                MensajeError = null;
                AlCambiarLineas();
            }
            catch (Exception ex)
            {
                MensajeError = $"No se han podido cargar las líneas del envío {Envio}: {ex.Message}";
            }
            finally
            {
                EstaProcesando = false;
            }
        }

        private void AlCambiarLineas()
        {
            Contador = ReglasAbonoEscaneando.Contador(Lineas);
            AbonarCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>Una lectura: suma, o dice en rojo y con un pitido por qué no. Vacía el cuadro para la siguiente.</summary>
        internal void Leer()
        {
            string codigo = Lectura;
            Lectura = string.Empty;
            ResultadoLecturaAbono resultado = ReglasAbonoEscaneando.Leer(Lineas, codigo);
            if (resultado.Tipo == TipoLecturaAbono.Vacia)
            {
                return;
            }
            LecturaConError = resultado.EsError;
            MensajeLectura = resultado.Mensaje;
            if (resultado.EsError)
            {
                try
                {
                    _pitar();
                }
                catch
                {
                    // sin sonido no pasa nada: el mensaje ya está en rojo
                }
            }
        }

        private bool PuedeAbonar() => !EstaProcesando && Lineas.Any(l => l.Vuelve > 0);

        /// <summary>Ensayo → confirmación → de verdad. Friend para los tests.</summary>
        internal async Task AbonarAsync()
        {
            if (!PuedeAbonar())
            {
                return;
            }
            MensajeError = null;
            _forzar = false;
            AbonoEnvioResultadoModel ensayo = await PedirAbono(ensayo: true);
            if (ensayo == null)
            {
                return;
            }
            if (!_dialogos.ShowConfirmationAnswer(TITULO, ReglasAbonoEscaneando.ResumenEnsayo(ensayo)))
            {
                return;
            }
            AbonoEnvioResultadoModel hecho = await PedirAbono(ensayo: false);
            if (hecho == null)
            {
                return;
            }
            _dialogos.ShowNotification(TITULO, ReglasAbonoEscaneando.TextoResultado(hecho));
            RaiseRequestClose(ResultadoBoton.OK);
        }

        /// <summary>
        /// POST …/Abono. Con 409 CAJA_NO_HA_VUELTO, a Almacén y Dirección se les pregunta (por defecto No) si abonar igualmente y, si
        /// sí, se repite con Forzar (y sigue forzado en el paso de verdad). Cualquier otro error, su Message en la ventana. Null si no.
        /// </summary>
        private async Task<AbonoEnvioResultadoModel> PedirAbono(bool ensayo)
        {
            while (true)
            {
                ApiRepartoException rechazo = null;
                EstaProcesando = true;
                try
                {
                    return await _servicio.AbonarLoQueHaVuelto(Envio, ReglasAbonoEscaneando.Construir(Lineas, ensayo, Motivo, _forzar));
                }
                catch (ApiRepartoException ex)
                {
                    rechazo = ex;
                }
                catch (Exception ex)
                {
                    MensajeError = $"No se ha podido abonar el envío {Envio}: {ex.Message}";
                    return null;
                }
                finally
                {
                    EstaProcesando = false;
                }

                if (rechazo.CodigoApi == CodigosCircuitoDevoluciones.CAJA_NO_HA_VUELTO && !_forzar)
                {
                    if (!_puedeForzar())
                    {
                        MensajeError = rechazo.Message + " Solo Almacén o Dirección pueden abonarlo sin que conste que la caja ha vuelto.";
                        return null;
                    }
                    if (!_dialogos.ShowConfirmationAnswer(TITULO_FORZAR, rechazo.Message + "\n\n¿Abonar igualmente lo leído, aunque no conste que la caja ha vuelto? " +
                        "Quedará apuntado que se ha forzado.", true))
                    {
                        MensajeError = rechazo.Message;
                        return null;
                    }
                    _forzar = true;
                    continue;
                }
                MensajeError = rechazo.Message; // DECISION_REENVIAR, ABONO_HECHO, SIN_FACTURA, LINEAS_INVALIDAS, SIN_SCRIPT…: tal cual
                return null;
            }
        }
    }
}
