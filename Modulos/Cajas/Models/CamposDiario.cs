using ControlesUsuario.Behaviors;
using ControlesUsuario.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>Una columna del diario que se puede copiar y pegar.</summary>
    public class CampoDiario
    {
        private readonly Func<LineaDiarioItem, string?> _leer;
        private readonly Action<LineaDiarioItem, string?> _escribir;
        private readonly int _maximo;
        private readonly string[] _nombres;

        internal CampoDiario(string clave, string cabecera, bool aLaVista, Func<LineaDiarioItem, string?> leer, Action<LineaDiarioItem, string?> escribir,
            int maximo = 0, params string[] otrosNombres)
        {
            Clave = clave;
            Cabecera = cabecera;
            ALaVista = aLaVista;
            _leer = leer;
            _escribir = escribir;
            _maximo = maximo;
            _nombres = otrosNombres.Concat(new[] { cabecera, clave }).Select(CamposDiario.Normalizar).Distinct().ToArray();
        }

        /// <summary>La misma que el SortMemberPath de su columna en la rejilla.</summary>
        public string Clave { get; }
        public string Cabecera { get; }
        /// <summary>Está a la vista de entrada; las demás se muestran en «Columnas».</summary>
        public bool ALaVista { get; }

        public string Leer(LineaDiarioItem linea) => _leer(linea) ?? string.Empty;

        /// <summary>Pone lo pegado. Devuelve por qué no se puede, o null.</summary>
        public string? Escribir(LineaDiarioItem linea, string? texto)
        {
            string limpio = (texto ?? string.Empty).Trim();
            if (_maximo > 0 && limpio.Length > _maximo && !(limpio.Contains('.') && Clave is nameof(LineaDiarioItem.Cuenta) or nameof(LineaDiarioItem.Contrapartida)))
            {
                return $"{Cabecera}: «{limpio}» no cabe ({_maximo} caracteres como mucho).";
            }
            linea.MensajeEdicion = null;
            _escribir(linea, limpio);
            string? error = linea.MensajeEdicion;
            linea.MensajeEdicion = null;
            return error;
        }

        /// <summary>Pone un código que ya se sabe que está bien (viene de su tabla), sin tocar lo que se le esté diciendo al usuario.</summary>
        internal void PonerCodigo(LineaDiarioItem linea, string codigo) => _escribir(linea, codigo);

        internal bool SeLlama(string nombreNormalizado) => _nombres.Contains(nombreNormalizado);
    }

    /// <summary>
    /// Nesto#669: las columnas del diario, en el orden de la rejilla: su cabecera, los nombres que se entienden al pegar de Excel y cómo se
    /// leen y se escriben. Es la única lista: la usan copiar, pegar y el menú «Columnas». El centro de coste va delante de la delegación y del
    /// departamento porque los rellena (Carlos): también al pegar sin cabeceras, que va por posición.
    /// </summary>
    public static class CamposDiario
    {
        public static readonly IReadOnlyList<CampoDiario> Todos = new List<CampoDiario>
        {
            new CampoDiario("Asiento", "Asiento", true, l => l.AsientoTexto, (l, t) => l.AsientoTexto = t!, 0, "Nº asiento", "Número de asiento"),
            new CampoDiario("Fecha", "Fecha", true, l => l.FechaTexto, (l, t) => l.FechaTexto = t!),
            new CampoDiario("TipoCuenta", "Tipo de cuenta", true, l => l.TipoCuenta, (l, t) => l.TipoCuentaTexto = t!, 0, "Tipo"),
            new CampoDiario("Cuenta", "Cuenta", true, l => l.Cuenta, (l, t) => l.Cuenta = t, 10, "Nº cuenta", "Número de cuenta", "Cliente", "Proveedor", "Subcuenta"),
            new CampoDiario("Contacto", "Contacto", true, l => l.Contacto, (l, t) => l.Contacto = t, 3),
            new CampoDiario("Concepto", "Concepto", true, l => l.Concepto, (l, t) => l.Concepto = t, 50, "Descripción", "Texto"),
            new CampoDiario("Debe", "Debe", true, l => l.DebeTexto, (l, t) => l.DebeTexto = t!, 0, "Importe debe"),
            new CampoDiario("Haber", "Haber", true, l => l.HaberTexto, (l, t) => l.HaberTexto = t!, 0, "Importe haber"),
            new CampoDiario("Documento", "Documento", true, l => l.Documento, (l, t) => l.Documento = t, 10, "Nº documento", "Número de documento"),
            new CampoDiario("Contrapartida", "Contrapartida", true, l => l.Contrapartida, (l, t) => l.Contrapartida = t, 10),
            new CampoDiario("CentroCoste", "Centro de coste", true, l => l.CentroCoste, (l, t) => l.CentroCoste = t, 3, "Centro coste"),
            new CampoDiario("Delegacion", "Delegación", true, l => l.Delegacion, (l, t) => l.Delegacion = t, 3),
            new CampoDiario("Departamento", "Departamento", true, l => l.Departamento, (l, t) => l.Departamento = t, 3),
            new CampoDiario("TipoApunte", "Tipo de apunte", false, l => l.TipoApunte, (l, t) => l.TipoApunte = t, 3),
            new CampoDiario("FormaVenta", "Forma de venta", false, l => l.FormaVenta, (l, t) => l.FormaVenta = t, 3, "Forma venta"),
            new CampoDiario("FormaPago", "Forma de pago", false, l => l.FormaPago, (l, t) => l.FormaPago = t, 3, "Forma pago"),
            new CampoDiario("FechaVencimiento", "Vencimiento", false, l => l.FechaVencimientoTexto, (l, t) => l.FechaVencimientoTexto = t!, 0, "Fecha vto", "Fecha de vencimiento"),
            new CampoDiario("Efecto", "Efecto", false, l => l.Efecto, (l, t) => l.Efecto = t, 3),
            new CampoDiario("Liquidado", "Liquida el movimiento", false, l => l.LiquidadoTexto, (l, t) => l.LiquidadoTexto = t!, 0, "Liquidado"),
            new CampoDiario("CajaLiquidada", "Caja liquidada", false, l => l.CajaLiquidada ? "Sí" : string.Empty, (l, t) => l.CajaLiquidada = EsSi(t)),
            new CampoDiario("DocumentoProveedor", "Documento del proveedor", false, l => l.DocumentoProveedor, (l, t) => l.DocumentoProveedor = t, 20, "Nº documento prov", "Documento proveedor"),
            new CampoDiario("FechaProveedor", "Fecha del proveedor", false, l => l.FechaProveedorTexto, (l, t) => l.FechaProveedorTexto = t!, 0, "Fecha proveedor"),
            new CampoDiario("IvaClienteProveedor", "IVA cliente o proveedor", false, l => l.IvaClienteProveedor, (l, t) => l.IvaClienteProveedor = t, 3, "IVA cliente", "IVA cliente/prov"),
            new CampoDiario("IvaProducto", "IVA producto", false, l => l.IvaProducto, (l, t) => l.IvaProducto = t, 3),
            new CampoDiario("Vendedor", "Vendedor", false, l => l.Vendedor, (l, t) => l.Vendedor = t, 3),
            new CampoDiario("Ccc", "CCC", false, l => l.Ccc, (l, t) => l.Ccc = t, 3),
            new CampoDiario("Ruta", "Ruta", false, l => l.Ruta, (l, t) => l.Ruta = t, 3),
            new CampoDiario("TipoRuta", "Tipo de ruta", false, l => l.TipoRuta, (l, t) => l.TipoRuta = t, 3),
            new CampoDiario("Origen", "Origen", false, l => l.Origen, (l, t) => l.Origen = t, 3),
            new CampoDiario("Remesa", "Remesa", false, l => l.Remesa, (l, t) => l.Remesa = t, 10, "Nº remesa")
        };

        /// <summary>Los campos enlazados con una tabla de códigos (su clave es el nombre en <see cref="CamposMaestros"/>), en el orden de la rejilla.</summary>
        public static readonly IReadOnlyList<string> Enlazados = new[]
        {
            CamposMaestros.CENTRO_COSTE, CamposMaestros.DELEGACION, CamposMaestros.DEPARTAMENTO, CamposMaestros.TIPO_APUNTE, CamposMaestros.FORMA_VENTA,
            CamposMaestros.FORMA_PAGO, CamposMaestros.IVA_CLIENTE_PROVEEDOR, CamposMaestros.IVA_PRODUCTO, CamposMaestros.VENDEDOR, CamposMaestros.RUTA, CamposMaestros.TIPO_RUTA
        };

        /// <summary>Lo que hay en la línea para ese campo enlazado, buscado en su tabla. Null si no se puede saber.</summary>
        internal static ResultadoCodigoMaestro? Resolver(CatalogoCodigosMaestros? catalogo, LineaDiarioItem linea, string clave)
            => ResolvedorCodigoMaestro.Resolver(catalogo, clave, PorClave(clave)?.Leer(linea), PorClave(CamposMaestros.DependeDe(clave))?.Leer(linea));

        /// <summary>Cabeceras que se entienden pero no se pegan: el nombre lo pone el programa.</summary>
        private static readonly string[] SoloDeLectura = { Normalizar("Nombre"), Normalizar("Nombre de la cuenta") };

        public static CampoDiario? PorClave(string? clave) => Todos.FirstOrDefault(c => c.Clave == clave);
        public static CampoDiario? PorCabecera(string? cabecera)
        {
            string nombre = Normalizar(cabecera);
            return nombre.Length == 0 ? null : Todos.FirstOrDefault(c => c.SeLlama(nombre));
        }
        internal static bool EsSoloDeLectura(string? cabecera) => SoloDeLectura.Contains(Normalizar(cabecera));

        /// <summary>Sin tildes, mayúsculas, espacios ni signos: «Nº Cuenta» → «ncuenta».</summary>
        internal static string Normalizar(string? texto)
        {
            var limpio = new StringBuilder();
            foreach (char c in (texto ?? string.Empty).Normalize(NormalizationForm.FormD))
            {
                if (c is 'º' or '°')
                {
                    continue;
                }
                if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    _ = limpio.Append(char.ToLowerInvariant(c));
                }
            }
            return limpio.ToString();
        }

        private static bool EsSi(string? texto) => Normalizar(texto) is "1" or "si" or "s" or "true" or "verdadero" or "x";

        /// <summary>
        /// Las líneas para el portapapeles, con cabeceras: las columnas <paramref name="claves"/> y, detrás, las que alguna línea tenga
        /// rellenas aunque no estén a la vista. Pegadas en Excel sirven de plantilla.
        /// </summary>
        public static string TextoParaCopiar(IReadOnlyCollection<LineaDiarioItem> lineas, IEnumerable<string> claves)
        {
            List<CampoDiario> campos = claves.Select(PorClave).Where(c => c != null).Select(c => c!).Distinct().ToList();
            campos.AddRange(Todos.Where(c => !campos.Contains(c) && lineas.Any(l => c.Leer(l).Length > 0)));
            var texto = new StringBuilder();
            _ = texto.Append(string.Join("\t", campos.Select(c => c.Cabecera))).Append("\r\n");
            foreach (LineaDiarioItem linea in lineas)
            {
                _ = texto.Append(string.Join("\t", campos.Select(c => c.Leer(linea).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')))).Append("\r\n");
            }
            return texto.ToString();
        }
    }
}
