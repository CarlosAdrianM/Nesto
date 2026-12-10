using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra.ViewModels
{
    /// <summary>
    /// Sección «Adjuntos» del detalle del pedido de compra (Carlos 10/12/26, documentos de proveedor en el blob, corte 1): lista los
    /// documentos que la API deja ver al usuario, los abre con el visor del sistema, añade (con el ámbito, si puede elegir entre más de
    /// uno) y quita con confirmación y motivo. Solo se enseña si la API dice que el usuario ve algún ámbito. Todo pasa por la API.
    /// </summary>
    public class DocumentosPedidoCompraViewModel : ObservableObject
    {
        internal const string TITULO = "Adjuntos del pedido";

        private readonly IServicioDocumentosProveedor _servicio;
        private readonly IServicioDialogos _dialogos;
        private Task<PermisosDocumentosProveedor> _permisosTask;
        private string _empresa;
        private int _pedido;

        public DocumentosPedidoCompraViewModel(IServicioDocumentosProveedor servicio, IServicioDialogos dialogos)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            ElegirFicheros = ElegirFicherosWpf;
            AbrirFichero = ruta => _ = Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
            CarpetaTemporal = Path.Combine(Path.GetTempPath(), "Nesto", "Documentos de proveedor");
            AbrirCommand = new AsyncRelayCommand<DocumentoProveedor>(Abrir);
            AnadirCommand = new AsyncRelayCommand(Anadir, () => PuedeSubir && _pedido > 0);
            QuitarCommand = new AsyncRelayCommand<DocumentoProveedor>(Quitar, d => d != null && d.PuedeQuitar);
        }

        /// <summary>Las rutas que elige el usuario (vacía si cancela). Cambiable en los tests.</summary>
        public Func<IList<string>> ElegirFicheros { get; set; }
        /// <summary>Abre un fichero con el visor del sistema. Cambiable en los tests.</summary>
        public Action<string> AbrirFichero { get; set; }
        public string CarpetaTemporal { get; set; }

        public ObservableCollection<DocumentoProveedor> Documentos { get; } = new ObservableCollection<DocumentoProveedor>();
        public ObservableCollection<string> Ambitos { get; } = new ObservableCollection<string>();

        private bool _visible;
        /// <summary>La API dice que el usuario ve algún ámbito y el pedido ya existe.</summary>
        public bool Visible
        {
            get => _visible;
            private set => SetProperty(ref _visible, value);
        }

        private bool _puedeSubir;
        public bool PuedeSubir
        {
            get => _puedeSubir;
            private set
            {
                if (SetProperty(ref _puedeSubir, value))
                {
                    AnadirCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Solo si puede elegir entre más de un ámbito.</summary>
        public bool PuedeElegirAmbito => Ambitos.Count > 1;

        private string _ambitoElegido;
        public string AmbitoElegido
        {
            get => _ambitoElegido;
            set => SetProperty(ref _ambitoElegido, value);
        }

        private bool _estaOcupado;
        public bool EstaOcupado
        {
            get => _estaOcupado;
            private set => SetProperty(ref _estaOcupado, value);
        }

        public bool HayDocumentos => Documentos.Count > 0;

        public IAsyncRelayCommand<DocumentoProveedor> AbrirCommand { get; }
        public IAsyncRelayCommand AnadirCommand { get; }
        public IAsyncRelayCommand<DocumentoProveedor> QuitarCommand { get; }

        /// <summary>Carga la sección para un pedido (si es el mismo que ya está cargado, no vuelve a preguntar). Nunca lanza.</summary>
        public async Task Cargar(string empresa, int pedido)
        {
            string empresaLimpia = (empresa ?? string.Empty).Trim();
            if (pedido <= 0 || string.IsNullOrEmpty(empresaLimpia) || _servicio == null)
            {
                _empresa = empresaLimpia;
                _pedido = 0;
                Documentos.Clear();
                Visible = false;
                AnadirCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(HayDocumentos));
                return;
            }
            if (empresaLimpia == _empresa && pedido == _pedido)
            {
                return;
            }
            _empresa = empresaLimpia;
            _pedido = pedido;
            AnadirCommand.NotifyCanExecuteChanged();

            PermisosDocumentosProveedor permisos = await LeerPermisos();
            if (permisos == null || !permisos.PuedeVer)
            {
                Visible = false;
                return;
            }
            AplicarPermisos(permisos);
            Visible = true;
            await Recargar();
        }

        private Task<PermisosDocumentosProveedor> LeerPermisos()
        {
            // Una vez por detalle: no cambian mientras se mira el pedido
            _permisosTask ??= _servicio.LeerPermisos();
            return _permisosTask;
        }

        private void AplicarPermisos(PermisosDocumentosProveedor permisos)
        {
            Ambitos.Clear();
            foreach (string ambito in permisos.Ambitos ?? new List<string>())
            {
                Ambitos.Add(ambito);
            }
            AmbitoElegido = !string.IsNullOrWhiteSpace(permisos.AmbitoPorDefecto) ? permisos.AmbitoPorDefecto : Ambitos.FirstOrDefault();
            PuedeSubir = permisos.PuedeSubir && Ambitos.Count > 0;
            OnPropertyChanged(nameof(PuedeElegirAmbito));
        }

        private async Task Recargar()
        {
            try
            {
                EstaOcupado = true;
                List<DocumentoProveedor> documentos = await _servicio.Listar(_empresa, _pedido);
                Documentos.Clear();
                foreach (DocumentoProveedor documento in documentos ?? new List<DocumentoProveedor>())
                {
                    Documentos.Add(documento);
                }
            }
            catch (Exception ex)
            {
                _dialogos?.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
                OnPropertyChanged(nameof(HayDocumentos));
            }
        }

        private async Task Abrir(DocumentoProveedor documento)
        {
            if (documento == null || _pedido <= 0)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                byte[] contenido = await _servicio.Descargar(_empresa, _pedido, documento.Id);
                string ruta = GuardarTemporal(CarpetaTemporal, documento.Id, documento.Nombre, contenido);
                AbrirFichero(ruta);
            }
            catch (Exception ex)
            {
                _dialogos?.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        private async Task Anadir()
        {
            if (!PuedeSubir || _pedido <= 0)
            {
                return;
            }
            IList<string> rutas = ElegirFicheros() ?? new List<string>();
            if (rutas.Count == 0)
            {
                return;
            }
            string ambito = string.IsNullOrWhiteSpace(AmbitoElegido) ? Ambitos.FirstOrDefault() : AmbitoElegido;
            try
            {
                EstaOcupado = true;
                List<DocumentoProveedor> creados = await _servicio.Subir(_empresa, _pedido, rutas, ambito);
                foreach (DocumentoProveedor creado in creados ?? new List<DocumentoProveedor>())
                {
                    Documentos.Add(creado);
                }
            }
            catch (Exception ex)
            {
                _dialogos?.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
                OnPropertyChanged(nameof(HayDocumentos));
            }
        }

        private async Task Quitar(DocumentoProveedor documento)
        {
            if (documento == null || !documento.PuedeQuitar || _pedido <= 0 || _dialogos == null)
            {
                return;
            }
            if (!_dialogos.ShowConfirmationAnswer(TITULO, $"¿Desea quitar «{documento.Nombre}» del pedido {_pedido}? El documento no se borra: deja de verse y queda constancia de quién lo quitó y por qué."))
            {
                return;
            }
            string motivo = _dialogos.GetText(TITULO, "Indique el motivo por el que quita el documento:");
            if (string.IsNullOrWhiteSpace(motivo))
            {
                _dialogos.ShowError("Sin motivo no se puede quitar el documento.");
                return;
            }
            try
            {
                EstaOcupado = true;
                await _servicio.Quitar(_empresa, _pedido, documento.Id, motivo.Trim());
                Documentos.Remove(documento);
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
                OnPropertyChanged(nameof(HayDocumentos));
            }
        }

        /// <summary>«{id} - {nombre}» en la carpeta temporal, con los caracteres no válidos cambiados por «_».</summary>
        internal static string GuardarTemporal(string carpeta, int id, string nombre, byte[] contenido)
        {
            Directory.CreateDirectory(carpeta);
            string soloNombre = Path.GetFileName((nombre ?? string.Empty).Replace('/', '\\'));
            char[] invalidos = Path.GetInvalidFileNameChars();
            string limpio = new string(soloNombre.Select(c => invalidos.Contains(c) ? '_' : c).ToArray()).Trim();
            if (string.IsNullOrWhiteSpace(limpio))
            {
                limpio = "documento";
            }
            string ruta = Path.Combine(carpeta, string.Format(CultureInfo.InvariantCulture, "{0} - {1}", id, limpio));
            File.WriteAllBytes(ruta, contenido ?? new byte[0]);
            return ruta;
        }

        private static IList<string> ElegirFicherosWpf()
        {
            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Adjuntar al pedido de compra",
                Multiselect = true,
                Filter = "PDF e imágenes|*.pdf;*.png;*.jpg;*.jpeg;*.gif;*.webp|PDF|*.pdf|Imágenes|*.png;*.jpg;*.jpeg;*.gif;*.webp"
            };
            return dialogo.ShowDialog() == true ? dialogo.FileNames : new string[0];
        }
    }
}
