using System;
using System.Collections.Generic;
using System.Linq;

namespace ControlesUsuario.Models
{
    /// <summary>
    /// Nesto#669: los campos enlazados que sabe leer la API (GET api/CodigosMaestros). El nombre es el mismo aquí, en la API y, en el Diario,
    /// en la clave de la columna.
    /// </summary>
    public static class CamposMaestros
    {
        public const string CENTRO_COSTE = "CentroCoste";
        public const string DELEGACION = "Delegacion";
        public const string DEPARTAMENTO = "Departamento";
        public const string FORMA_VENTA = "FormaVenta";
        public const string FORMA_PAGO = "FormaPago";
        public const string VENDEDOR = "Vendedor";
        public const string RUTA = "Ruta";
        public const string TIPO_RUTA = "TipoRuta";
        public const string TIPO_APUNTE = "TipoApunte";
        public const string DIARIO = "Diario";
        public const string IVA_PRODUCTO = "IvaProducto";
        public const string IVA_CLIENTE_PROVEEDOR = "IvaClienteProveedor";

        /// <summary>La imputación de una línea: los que piden las pantallas de compras.</summary>
        public static readonly IReadOnlyList<string> Imputacion = new[] { CENTRO_COSTE, DELEGACION, DEPARTAMENTO, FORMA_VENTA };

        /// <summary>El campo del que depende otro (el mismo departamento existe en varias delegaciones), o null.</summary>
        public static string DependeDe(string campo) => campo == DEPARTAMENTO ? DELEGACION : null;

        internal static string Nombre(string campo) => campo switch
        {
            CENTRO_COSTE => "centro de coste",
            DELEGACION => "delegación",
            DEPARTAMENTO => "departamento",
            FORMA_VENTA => "forma de venta",
            FORMA_PAGO => "forma de pago",
            VENDEDOR => "vendedor",
            RUTA => "ruta",
            TIPO_RUTA => "tipo de ruta",
            TIPO_APUNTE => "tipo de apunte",
            DIARIO => "diario",
            IVA_PRODUCTO => "IVA de producto",
            IVA_CLIENTE_PROVEEDOR => "IVA de cliente o proveedor",
            _ => campo
        };
    }

    /// <summary>Un código tal como está en su tabla.</summary>
    public class CodigoMaestro
    {
        public string Codigo { get; set; }
        public string Descripcion { get; set; }
        public bool Anulado { get; set; }
        /// <summary>Lo que se rellena al elegirlo (campo → código): el centro de coste, su delegación y su departamento.</summary>
        public Dictionary<string, string> Rellena { get; set; }
        /// <summary>Dentro de qué vale (campo → código): el departamento, dentro de su delegación.</summary>
        public Dictionary<string, string> DependeDe { get; set; }
    }

    /// <summary>Los códigos leídos de una empresa. Inmutable: al leer más campos se hace otro.</summary>
    public class CatalogoCodigosMaestros
    {
        public static readonly CatalogoCodigosMaestros Vacio = new CatalogoCodigosMaestros(null);

        private readonly Dictionary<string, IReadOnlyList<CodigoMaestro>> _campos;

        public CatalogoCodigosMaestros(IDictionary<string, IReadOnlyList<CodigoMaestro>> campos)
            => _campos = campos == null ? new Dictionary<string, IReadOnlyList<CodigoMaestro>>() : new Dictionary<string, IReadOnlyList<CodigoMaestro>>(campos);

        /// <summary>¿Se sabe qué códigos tiene ese campo? Una lista vacía no es saberlo: todo saldría como que no existe.</summary>
        public bool Conoce(string campo) => campo != null && _campos.TryGetValue(campo, out IReadOnlyList<CodigoMaestro> codigos) && codigos.Count > 0;

        public IReadOnlyList<CodigoMaestro> Codigos(string campo) => Conoce(campo) ? _campos[campo] : Array.Empty<CodigoMaestro>();

        internal CatalogoCodigosMaestros Con(IDictionary<string, IReadOnlyList<CodigoMaestro>> nuevos)
        {
            var todos = new Dictionary<string, IReadOnlyList<CodigoMaestro>>(_campos);
            foreach (KeyValuePair<string, IReadOnlyList<CodigoMaestro>> nuevo in nuevos)
            {
                todos[nuevo.Key] = nuevo.Value;
            }
            return new CatalogoCodigosMaestros(todos);
        }
    }

    /// <summary>Lo que se sabe de un código escrito en un campo enlazado.</summary>
    public class ResultadoCodigoMaestro
    {
        public string Campo { get; set; }
        /// <summary>Lo que escribió el usuario, sin espacios.</summary>
        public string Escrito { get; set; }
        public bool Encontrado { get; set; }
        /// <summary>Como está en la tabla («CA» aunque se escriba «ca»). Si no se ha encontrado, null.</summary>
        public string Codigo { get; set; }
        public string Descripcion { get; set; }
        public bool Anulado { get; set; }
        /// <summary>Campo → código, solo los que tienen algo. Nunca null.</summary>
        public IReadOnlyDictionary<string, string> Rellena { get; set; } = new Dictionary<string, string>();
        /// <summary>El valor del campo del que depende con el que se ha buscado (la delegación del departamento), o null.</summary>
        public string DentroDe { get; set; }
    }

    /// <summary>Nesto#669: el código de la tabla que corresponde a lo escrito. Puro: lo usan las casillas (CampoMaestro) y el pegado de Excel.</summary>
    public static class ResolvedorCodigoMaestro
    {
        /// <param name="valorDelQueDepende">Si el campo depende de otro (<see cref="CamposMaestros.DependeDe"/>), lo que hay en ese otro; vacío = en cualquiera.</param>
        /// <returns>Null si no se puede saber: no hay nada escrito o no se han podido leer los códigos de ese campo.</returns>
        public static ResultadoCodigoMaestro Resolver(CatalogoCodigosMaestros catalogo, string campo, string escrito, string valorDelQueDepende = null)
        {
            string limpio = escrito?.Trim();
            if (string.IsNullOrEmpty(limpio) || catalogo == null || !catalogo.Conoce(campo))
            {
                return null;
            }
            string padre = CamposMaestros.DependeDe(campo);
            string dentroDe = padre == null || string.IsNullOrWhiteSpace(valorDelQueDepende) ? null : valorDelQueDepende.Trim();
            CodigoMaestro encontrado = catalogo.Codigos(campo)
                .Where(c => Igual(c.Codigo, limpio) && (dentroDe == null || ValeDentroDe(c, padre, dentroDe)))
                .OrderBy(c => c.Anulado).ThenBy(c => c.Codigo.Trim() == limpio ? 0 : 1)
                .FirstOrDefault();
            var resultado = new ResultadoCodigoMaestro { Campo = campo, Escrito = limpio, DentroDe = dentroDe };
            if (encontrado != null)
            {
                resultado.Encontrado = true;
                resultado.Codigo = encontrado.Codigo.Trim();
                resultado.Descripcion = encontrado.Descripcion?.Trim();
                resultado.Anulado = encontrado.Anulado;
                resultado.Rellena = (encontrado.Rellena ?? new Dictionary<string, string>())
                    .Where(r => !string.IsNullOrWhiteSpace(r.Value)).ToDictionary(r => r.Key, r => r.Value.Trim());
            }
            return resultado;
        }

        private static bool ValeDentroDe(CodigoMaestro codigo, string padre, string valor)
            => codigo.DependeDe == null || !codigo.DependeDe.TryGetValue(padre, out string suyo) || string.IsNullOrWhiteSpace(suyo) || Igual(suyo, valor);

        private static bool Igual(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Nesto#669: cómo pone una línea (del Diario, de un pedido de compra…) lo que dice el resolvedor, y los avisos de sus códigos: los que no
    /// existen y los anulados. No impiden escribir ni guardar.
    /// </summary>
    public class CodigosMaestrosDeLinea
    {
        private readonly Func<string, string> _leer;
        private readonly Action<string, string> _poner;
        private readonly SortedDictionary<string, ResultadoCodigoMaestro> _avisos = new SortedDictionary<string, ResultadoCodigoMaestro>(StringComparer.Ordinal);

        /// <param name="leer">Lo que hay en un campo de la línea.</param>
        /// <param name="poner">Lo cambia; un campo que la línea no tiene, no hace nada.</param>
        public CodigosMaestrosDeLinea(Func<string, string> leer, Action<string, string> poner)
        {
            _leer = leer;
            _poner = poner;
        }

        public string NoExisten => Textos(r => !r.Encontrado);
        public string Anulados => Textos(r => r.Encontrado);

        /// <summary>
        /// Deja el código como está en la tabla y rellena los campos que trae, aunque tuvieran otra cosa. Si mientras se leía se ha escrito otro
        /// código, no hace nada.
        /// </summary>
        /// <param name="rellenar">Qué campos se pueden rellenar (al pegar, solo los que vienen vacíos). Sin él, todos.</param>
        public void Aplicar(ResultadoCodigoMaestro resultado, Func<string, bool> rellenar = null)
        {
            if (resultado == null || !string.Equals(_leer(resultado.Campo)?.Trim(), resultado.Escrito, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (resultado.Encontrado)
            {
                _poner(resultado.Campo, resultado.Codigo);
                foreach (KeyValuePair<string, string> otro in resultado.Rellena)
                {
                    if (rellenar == null || rellenar(otro.Key))
                    {
                        _poner(otro.Key, otro.Value);
                    }
                }
            }
            Olvidar(resultado.Campo);
            if (!resultado.Encontrado || resultado.Anulado)
            {
                _avisos[resultado.Campo] = resultado;
            }
        }

        /// <summary>El campo ha cambiado: lo que se dijo de él (y de los que dependen de él) ya no vale. True si había algo.</summary>
        public bool Olvidar(string campo)
        {
            List<string> suyos = _avisos.Keys.Where(c => c == campo || CamposMaestros.DependeDe(c) == campo).ToList();
            suyos.ForEach(c => _avisos.Remove(c));
            return suyos.Count > 0;
        }

        private string Textos(Func<ResultadoCodigoMaestro, bool> cuales)
        {
            string texto = string.Join(" ", _avisos.Values.Where(cuales).Select(Texto));
            return texto.Length == 0 ? null : texto;
        }

        /// <summary>Lo que hay que decir del código, o null si está bien.</summary>
        public static string Texto(ResultadoCodigoMaestro r)
        {
            if (r == null || (r.Encontrado && !r.Anulado))
            {
                return null;
            }
            string nombre = CamposMaestros.Nombre(r.Campo);
            if (r.Encontrado)
            {
                return $"El código «{r.Codigo}» de {nombre} está anulado.";
            }
            string dentro = r.DentroDe == null ? string.Empty : $" en la {CamposMaestros.Nombre(CamposMaestros.DependeDe(r.Campo))} «{r.DentroDe}»";
            return $"No existe el código «{r.Escrito}» de {nombre}{dentro}.";
        }
    }
}
