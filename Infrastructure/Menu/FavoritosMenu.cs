using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Nesto.Infrastructure.Menu
{
    /// <summary>
    /// Sugerencia 1759 (Laura, Carlos 22/12/26): las entradas FAVORITAS del menú lateral, como el «Acceso rápido» del Explorador
    /// de Windows. Arriba del todo, un grupo «Favoritos» (solo si hay alguno) con las que el usuario ha fijado, en el orden en que
    /// las fijó (la última, abajo: como el Acceso rápido). Cada entrada sigue además en su sitio de siempre. Se marcan y desmarcan
    /// desde la propia entrada (menú contextual, también con el teclado: tecla de menú o Mayús+F10). C# puro, sin WPF-UI: el panel
    /// del ejecutable lo pinta.
    /// <list type="bullet">
    /// <item>Se guarda por usuario en el parámetro <c>NavegacionLateralFavoritos</c>, y no el texto de la entrada sino SU CLAVE
    /// («Pestaña › Grupo › Botón») resumida en una huella de <see cref="LONGITUD_HUELLA"/> caracteres (<see cref="Huella"/>):
    /// la columna Valor de ParametrosUsuario es char(162) y no acentuada (varchar), así que la clave entera solo dejaría 3 o 4
    /// favoritos y el «›» y las tildes podrían no volver iguales. Separadas por «;». Como mucho <see cref="MAXIMO"/>.</item>
    /// <item>Una huella que ya no corresponde a ninguna entrada (la entrada ha desaparecido o ha cambiado su clave) no se pinta ni
    /// rompe nada; se conserva mientras quepa (por si vuelve) y es lo primero que se tira si hace falta sitio.</item>
    /// <item>Una entrada que el usuario no puede usar (sin permiso: <see cref="ElementoMenuBase.Mostrar"/> = false) tampoco se pinta
    /// en «Favoritos»: el panel enlaza su visibilidad con la misma <see cref="ElementoMenuBase.Mostrar"/> que en su sitio.</item>
    /// <item>Sin la fila «(defecto)» del parámetro (o sin poder leerlo) no hay favoritos y no se ofrece marcarlos
    /// (<see cref="Disponible"/> = false): nunca da error al usuario.</item>
    /// </list>
    /// </summary>
    public sealed class FavoritosMenu : ObservableObject
    {
        public const string TITULO_GRUPO = "Favoritos";
        /// <summary>El icono del grupo (un <c>SymbolRegular</c> de WPF-UI, como texto).</summary>
        public const string ICONO_GRUPO = "Star24";
        public const string AYUDA_GRUPO = "Sus pantallas favoritas. Para añadir o quitar una, pulse sobre ella con el botón derecho (o con la tecla de menú).";

        public const string TEXTO_ANADIR = "Añadir a favoritos";
        public const string TEXTO_QUITAR = "Quitar de favoritos";

        /// <summary>Separador de las huellas en el valor del parámetro.</summary>
        public const char SEPARADOR = ';';

        /// <summary>Caracteres de cada huella (hexadecimal en minúsculas).</summary>
        public const int LONGITUD_HUELLA = 6;

        /// <summary>Lo que cabe en la columna Valor de ParametrosUsuario (char(162)).</summary>
        public const int LONGITUD_MAXIMA_VALOR = 162;

        /// <summary>Favoritos como mucho: 20 × 7 − 1 = 139 caracteres, dentro de los 162 de la columna.</summary>
        public const int MAXIMO = 20;

        public static readonly string TEXTO_LLENO = $"Ya tiene {MAXIMO} favoritos: quite alguno para añadir otro.";

        /// <summary>Entradas a las que se les ha cambiado el nombre (y, con él, la clave): quien las tenía de favoritas las conserva.</summary>
        private static readonly Dictionary<string, string> RENOMBRADAS = new Dictionary<string, string>
        {
            [Huella(MapaMenuPorRol.Clave("Contabilidad", "Diario", "Diario"))] = Huella(MapaMenuPorRol.Clave("Contabilidad", "Diario contable", "Diario contable")) // Nesto#669
        };

        private readonly Func<string> _leer;
        private readonly Action<string> _guardar;
        private readonly Action<Exception, string> _registrarError;
        private readonly List<string> _huellas = new List<string>();
        private Dictionary<string, ElementoMenu> _porHuella = new Dictionary<string, ElementoMenu>(StringComparer.Ordinal);
        private bool _leido;
        private bool _disponible;
        private bool _hayFavoritos;

        /// <param name="leer">Lee <c>NavegacionLateralFavoritos</c> (null o si lanza: no hay favoritos ni se pueden marcar).</param>
        /// <param name="guardar">Guarda <c>NavegacionLateralFavoritos</c> (null: no se pueden marcar).</param>
        /// <param name="registrarError">Error y contexto de un fallo no fatal (en Nesto, a ELMAH).</param>
        public FavoritosMenu(Func<string> leer = null, Action<string> guardar = null, Action<Exception, string> registrarError = null)
        {
            _leer = leer;
            _guardar = guardar;
            _registrarError = registrarError;
            AlternarCommand = new RelayCommand<ElementoMenu>(Alternar, PuedeAlternar);
        }

        /// <summary>Las favoritas que existen en el menú, en el orden en que se fijaron (las sin permiso también: el panel las oculta).</summary>
        public ObservableCollection<ElementoMenu> Elementos { get; } = new ObservableCollection<ElementoMenu>();

        /// <summary>Si se pueden marcar favoritos (el parámetro se ha podido leer y hay con qué guardarlo).</summary>
        public bool Disponible
        {
            get => _disponible;
            private set => SetProperty(ref _disponible, value);
        }

        /// <summary>true si alguna favorita se puede mostrar: si no, el grupo «Favoritos» no se pinta.</summary>
        public bool HayFavoritos
        {
            get => _hayFavoritos;
            private set => SetProperty(ref _hayFavoritos, value);
        }

        /// <summary>Añade o quita la entrada (el parámetro del comando es el <see cref="ElementoMenu"/>).</summary>
        public IRelayCommand<ElementoMenu> AlternarCommand { get; }

        /// <summary>Las huellas guardadas, en orden (también las que ya no corresponden a ninguna entrada). Para las pruebas.</summary>
        public IReadOnlyList<string> Huellas => _huellas;

        /// <summary>
        /// Lee el parámetro (solo la primera vez) y busca cada favorita entre <paramref name="candidatos"/> (las entradas del
        /// menú: <see cref="FiltroCatalogoMenu.Candidatos"/>). Nunca lanza.
        /// </summary>
        public void Cargar(IEnumerable<ElementoMenu> candidatos)
        {
            try
            {
                if (!_leido)
                {
                    _leido = true;
                    LeerParametro();
                }
                _porHuella = new Dictionary<string, ElementoMenu>(StringComparer.Ordinal);
                foreach (ElementoMenu elemento in candidatos ?? Enumerable.Empty<ElementoMenu>())
                {
                    if (elemento == null)
                    {
                        continue;
                    }
                    string huella = Huella(elemento.Clave);
                    if (!_porHuella.ContainsKey(huella))
                    {
                        _porHuella.Add(huella, elemento); // dos entradas con la misma clave: la primera, como en el panel
                    }
                }
                Resolver();
            }
            catch (Exception ex)
            {
                Registrar(ex, "NavegacionLateral: cargar los favoritos");
            }
        }

        public bool EsFavorito(ElementoMenu elemento)
            => elemento != null && _huellas.Contains(Huella(elemento.Clave));

        /// <summary>
        /// Si se puede añadir o quitar la entrada: el parámetro está disponible, la entrada es del menú y, para añadirla,
        /// no se ha llegado al <see cref="MAXIMO"/>.
        /// </summary>
        public bool PuedeAlternar(ElementoMenu elemento)
        {
            if (!Disponible || elemento == null || !_porHuella.ContainsKey(Huella(elemento.Clave)))
            {
                return false;
            }
            return EsFavorito(elemento) || Elementos.Count < MAXIMO;
        }

        /// <summary>El texto de la opción del menú contextual para esta entrada.</summary>
        public string TextoAlternar(ElementoMenu elemento)
        {
            if (EsFavorito(elemento))
            {
                return TEXTO_QUITAR;
            }
            return PuedeAlternar(elemento) || !Disponible ? TEXTO_ANADIR : TEXTO_ANADIR + " (" + TEXTO_LLENO + ")";
        }

        /// <summary>Añade la entrada al final de «Favoritos» o la quita, y lo guarda. Nunca lanza.</summary>
        public void Alternar(ElementoMenu elemento)
        {
            try
            {
                if (!PuedeAlternar(elemento))
                {
                    return;
                }
                string huella = Huella(elemento.Clave);
                if (_huellas.Contains(huella))
                {
                    _ = _huellas.Remove(huella);
                }
                else
                {
                    // Sitio: primero se tiran las huellas que ya no corresponden a ninguna entrada (las más antiguas antes)
                    while (_huellas.Count >= MAXIMO)
                    {
                        string huerfana = _huellas.FirstOrDefault(h => !_porHuella.ContainsKey(h));
                        if (huerfana == null)
                        {
                            return; // no debería pasar: PuedeAlternar ya lo ha mirado
                        }
                        _ = _huellas.Remove(huerfana);
                    }
                    _huellas.Add(huella);
                }
                Resolver();
                Guardar();
            }
            catch (Exception ex)
            {
                Registrar(ex, "NavegacionLateral: añadir o quitar un favorito");
            }
        }

        // ── La regla del valor guardado (PURA) ────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// La huella de una clave del menú: FNV-1a de 32 bits sobre sus caracteres, plegada a 24 bits y en hexadecimal
        /// (<see cref="LONGITUD_HUELLA"/> caracteres). Estable entre versiones y máquinas (no usa GetHashCode). Que no se
        /// repitan entre las entradas del mapa lo vigila una prueba.
        /// </summary>
        public static string Huella(string clave)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char caracter in clave ?? string.Empty)
                {
                    hash ^= caracter;
                    hash *= 16777619;
                }
                uint plegado = (hash >> 24) ^ (hash & 0xFFFFFF);
                return plegado.ToString("x6");
            }
        }

        /// <summary>Las huellas de un valor guardado: separadas por «;», sin repetidas ni basura, como mucho <see cref="MAXIMO"/>.</summary>
        public static IReadOnlyList<string> LeerValor(string valor)
        {
            var huellas = new List<string>();
            if (string.IsNullOrWhiteSpace(valor))
            {
                return huellas;
            }
            foreach (string parte in valor.Split(SEPARADOR))
            {
                string huella = parte.Trim().ToLowerInvariant();
                if (EsHuella(huella) && !huellas.Contains(huella))
                {
                    huellas.Add(huella);
                    if (huellas.Count == MAXIMO)
                    {
                        break;
                    }
                }
            }
            return huellas;
        }

        /// <summary>El valor que se guarda: las huellas separadas por «;» (vacío si no hay ninguna).</summary>
        public static string ComponerValor(IEnumerable<string> huellas)
            => string.Join(SEPARADOR.ToString(), (huellas ?? Enumerable.Empty<string>()).Take(MAXIMO));

        private static bool EsHuella(string texto)
            => texto.Length == LONGITUD_HUELLA && texto.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

        // ── Internos ───────────────────────────────────────────────────────────────────────────────────────────────────────

        private void LeerParametro()
        {
            _huellas.Clear();
            if (_leer == null || _guardar == null)
            {
                Disponible = false;
                return;
            }
            try
            {
                _huellas.AddRange(LeerValor(_leer()).Select(h => RENOMBRADAS.TryGetValue(h, out string nueva) ? nueva : h).Distinct());
                Disponible = true;
            }
            catch (Exception ex)
            {
                // Sin la fila «(defecto)» (o sin servidor): sin favoritos y sin ofrecer marcarlos
                Disponible = false;
                Registrar(ex, "NavegacionLateral: leer NavegacionLateralFavoritos");
            }
        }

        private void Guardar()
        {
            string valor = ComponerValor(_huellas);
            if (valor.Length > LONGITUD_MAXIMA_VALOR)
            {
                return; // con MAXIMO y LONGITUD_HUELLA no pasa nunca: mejor no guardar que cortar una huella
            }
            try
            {
                _guardar?.Invoke(valor);
            }
            catch (Exception ex)
            {
                Registrar(ex, "NavegacionLateral: guardar NavegacionLateralFavoritos");
            }
        }

        private void Resolver()
        {
            List<ElementoMenu> nuevos = _huellas
                .Where(h => _porHuella.ContainsKey(h))
                .Select(h => _porHuella[h])
                .Distinct()
                .ToList();

            foreach (ElementoMenu anterior in Elementos.Except(nuevos).ToList())
            {
                anterior.MostrarCambiado -= AlCambiarMostrar;
            }
            foreach (ElementoMenu nuevo in nuevos.Except(Elementos).ToList())
            {
                nuevo.MostrarCambiado += AlCambiarMostrar;
            }
            if (!Elementos.SequenceEqual(nuevos))
            {
                Elementos.Clear();
                foreach (ElementoMenu elemento in nuevos)
                {
                    Elementos.Add(elemento);
                }
            }
            RecalcularHayFavoritos();
            AlternarCommand.NotifyCanExecuteChanged();
        }

        private void AlCambiarMostrar(object sender, EventArgs e) => RecalcularHayFavoritos();

        private void RecalcularHayFavoritos() => HayFavoritos = Elementos.Any(e => e.Mostrar);

        private void Registrar(Exception error, string contexto)
        {
            try
            {
                _registrarError?.Invoke(error, contexto);
            }
            catch
            {
                // El registro de errores nunca rompe el panel
            }
        }
    }
}
