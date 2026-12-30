using CommunityToolkit.Mvvm.ComponentModel;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Models.ReglasContabilizacion;
using Nesto.Modulos.PedidoCompra;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>
    /// El panel «extracto del proveedor» del cuadre de banco (Carlos 30/12/26). Un solo panel con dos disparadores:
    /// el apunte de contabilidad seleccionado a la derecha (las líneas de proveedor de su asiento, lo de siempre) y la regla que ha
    /// encontrado al proveedor del apunte del banco (sus movimientos pendientes). Manda lo último que ha seleccionado el usuario; si eso
    /// no lleva a ningún proveedor, se enseña lo otro. No abre ventanas: si una lectura falla, lo dice en el propio panel.
    /// Todo se llama desde el hilo de la UI.
    /// </summary>
    public class ExtractoProveedorCuadre : ObservableObject
    {
        /// <summary>Lo que enseña cada disparador. Sin proveedor identificado no compite con el otro.</summary>
        private sealed record Contenido(bool IdentificaProveedor, string Cabecera, List<ExtractoProveedorDTO> Movimientos, string Aviso)
        {
            public static readonly Contenido Vacio = new(false, string.Empty, [], string.Empty);
        }

        private readonly IBancosService _bancosService;
        private readonly IServicioExtractoProveedor _servicioExtracto;
        private readonly ISelectorProveedorService _servicioProveedores;

        private Contenido _delAsiento = Contenido.Vacio;
        private Contenido _deLaRegla = Contenido.Vacio;
        private bool _mandaElBanco;

        private int _versionAsiento;
        private int _versionRegla;
        private ProveedorDeRegla? _proveedorLeyendo;
        // El último extracto leído por la regla: dos apuntes seguidos del mismo proveedor no lo leen dos veces
        private ProveedorDeRegla? _proveedorLeido;
        private Contenido _contenidoLeido = Contenido.Vacio;

        internal ExtractoProveedorCuadre(IBancosService bancosService, IServicioExtractoProveedor servicioExtracto, ISelectorProveedorService servicioProveedores)
        {
            _bancosService = bancosService;
            _servicioExtracto = servicioExtracto;
            _servicioProveedores = servicioProveedores;
        }

        private List<ExtractoProveedorDTO> _movimientos = [];
        public List<ExtractoProveedorDTO> Movimientos { get => _movimientos; private set => SetProperty(ref _movimientos, value); }

        private string _cabecera = string.Empty;
        /// <summary>De qué proveedor es (número y nombre) y de dónde sale.</summary>
        public string Cabecera { get => _cabecera; private set => SetProperty(ref _cabecera, value); }

        private string _aviso = string.Empty;
        /// <summary>Por qué no se ha podido leer; vacío si no hay nada que avisar.</summary>
        public string Aviso { get => _aviso; private set => SetProperty(ref _aviso, value); }

        /// <summary>La lectura de la regla en curso (o la última). Para tests.</summary>
        internal Task LecturaRegla { get; private set; } = Task.CompletedTask;

        /// <summary>La lectura del asiento en curso (o la última). Para tests.</summary>
        internal Task LecturaAsiento { get; private set; } = Task.CompletedTask;

        #region Disparador 1: el apunte de contabilidad seleccionado a la derecha

        internal void SeleccionarAsiento(int? asiento)
        {
            _mandaElBanco = false;
            int version = ++_versionAsiento;
            if (asiento is null)
            {
                _delAsiento = Contenido.Vacio;
                Pintar();
                return;
            }
            LecturaAsiento = LeerAsiento(asiento.Value, version);
        }

        private async Task LeerAsiento(int asiento, int version)
        {
            Contenido contenido;
            try
            {
                List<ExtractoProveedorDTO> movimientos = await _bancosService.LeerExtractoProveedorAsiento(Constantes.Empresas.EMPRESA_DEFECTO, asiento) ?? [];
                contenido = movimientos.Count == 0 ? Contenido.Vacio : new Contenido(true, CabeceraAsiento(asiento, movimientos), movimientos, string.Empty);
            }
            catch (Exception ex)
            {
                contenido = new Contenido(false, string.Empty, [], $"No se ha podido leer el extracto de proveedor del asiento {asiento}: {ex.Message}");
            }
            if (version != _versionAsiento)
            {
                return; // Ya hay otro apunte seleccionado
            }
            _delAsiento = contenido;
            Pintar();
        }

        private static string CabeceraAsiento(int asiento, List<ExtractoProveedorDTO> movimientos)
        {
            List<string> numeros = movimientos.Select(m => m.Proveedor?.Trim() ?? string.Empty).Distinct().ToList();
            return numeros.Count == 1
                ? $"Extracto del proveedor {NumeroYNombre(numeros[0], movimientos[0].Nombre)}: asiento {asiento}"
                : $"Extracto de {numeros.Count} proveedores: asiento {asiento}";
        }

        #endregion

        #region Disparador 2: la regla del apunte del banco

        /// <summary>
        /// Ha cambiado la selección del banco: el extracto del apunte anterior se quita ya, sin esperar a que se evalúen las reglas.
        /// </summary>
        internal void CambiarSeleccionBanco()
        {
            _mandaElBanco = true;
            DescartarLecturaRegla();
            _deLaRegla = Contenido.Vacio;
            Pintar();
        }

        /// <summary>
        /// El resultado de evaluar las reglas (null = ninguna, o la que hay no encuentra proveedor). También llega al cambiar solo la
        /// selección de contabilidad: por eso aquí no se toca quién manda.
        /// </summary>
        internal void MostrarProveedorDeRegla(ProveedorDeRegla? proveedor)
        {
            if (proveedor is null)
            {
                OlvidarLeido();
                DescartarLecturaRegla();
                _deLaRegla = Contenido.Vacio;
                Pintar();
                return;
            }
            if (proveedor == _proveedorLeido)
            {
                _deLaRegla = _contenidoLeido;
                Pintar();
                return;
            }
            if (proveedor == _proveedorLeyendo)
            {
                return; // Ya se está leyendo
            }
            DescartarLecturaRegla();
            _proveedorLeyendo = proveedor;
            LecturaRegla = LeerProveedor(proveedor, _versionRegla);
        }

        /// <summary>El extracto leído puede haber cambiado (se ha contabilizado o se recarga la ventana): la próxima vez se lee otra vez.</summary>
        internal void OlvidarLeido()
        {
            _proveedorLeido = null;
            _contenidoLeido = Contenido.Vacio;
        }

        private void DescartarLecturaRegla()
        {
            _versionRegla++;
            _proveedorLeyendo = null;
        }

        private async Task LeerProveedor(ProveedorDeRegla proveedor, int version)
        {
            Contenido contenido;
            bool leido = false;
            try
            {
                Task<string> nombreTask = LeerNombre(proveedor); // a la vez que los movimientos; nunca falla
                List<MovimientoExtractoProveedor> pendientes = await _servicioExtracto.LeerPendientes(proveedor.Numero, proveedor.Empresa) ?? [];
                string nombre = await nombreTask;
                string cabecera = $"Extracto del proveedor {NumeroYNombre(proveedor.Numero, nombre)}: "
                    + (pendientes.Count == 0 ? "no tiene movimientos pendientes" : "movimientos pendientes")
                    + $" (empresa {proveedor.Empresa}), por el apunte del banco";
                contenido = new Contenido(true, cabecera, pendientes.Select(m => ALinea(m, nombre)).ToList(), string.Empty);
                leido = true;
            }
            catch (Exception ex)
            {
                contenido = new Contenido(true, $"Extracto del proveedor {proveedor.Numero}", [], $"No se ha podido leer el extracto del proveedor: {ex.Message}");
            }
            if (version != _versionRegla)
            {
                return; // El apunte del banco ya es otro
            }
            _proveedorLeyendo = null;
            if (leido)
            {
                _proveedorLeido = proveedor;
                _contenidoLeido = contenido;
            }
            _deLaRegla = contenido;
            Pintar();
        }

        /// <summary>El nombre solo es para que se lea en la cabecera: si no se consigue, sale el número.</summary>
        private async Task<string> LeerNombre(ProveedorDeRegla proveedor)
        {
            try
            {
                return (await _servicioProveedores.CargarProveedor(proveedor.Empresa, proveedor.Numero, string.Empty))?.Nombre?.Trim() ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static ExtractoProveedorDTO ALinea(MovimientoExtractoProveedor movimiento, string nombre) => new()
        {
            Id = movimiento.Id,
            Empresa = movimiento.Empresa,
            Proveedor = movimiento.Proveedor,
            Nombre = nombre,
            Contacto = movimiento.Contacto,
            Documento = movimiento.Documento,
            DocumentoProveedor = movimiento.DocumentoProveedor,
            Delegacion = movimiento.Delegacion,
            FormaVenta = movimiento.FormaVenta,
            Importe = movimiento.Importe,
            ImportePendiente = movimiento.ImportePendiente
        };

        #endregion

        private static string NumeroYNombre(string numero, string? nombre)
            => string.IsNullOrWhiteSpace(nombre) || nombre.Trim() == numero ? numero : $"{numero} {nombre.Trim()}";

        /// <summary>EL punto que decide qué extracto se ve.</summary>
        private void Pintar()
        {
            (Contenido manda, Contenido otro) = _mandaElBanco ? (_deLaRegla, _delAsiento) : (_delAsiento, _deLaRegla);
            Contenido elegido = manda.IdentificaProveedor ? manda
                : otro.IdentificaProveedor ? otro
                : manda.Aviso.Length > 0 ? manda : otro;
            Movimientos = elegido.Movimientos;
            Cabecera = elegido.Cabecera;
            Aviso = elegido.Aviso;
        }
    }
}
