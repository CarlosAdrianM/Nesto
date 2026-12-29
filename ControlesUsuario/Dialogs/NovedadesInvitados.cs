using CommunityToolkit.Mvvm.ComponentModel;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ControlesUsuario.Dialogs
{
    /// <summary>NestoAPI#936: un usuario al que se puede invitar, con su casilla.</summary>
    public class InvitableItem : ObservableObject
    {
        private readonly Action _alCambiar;

        internal InvitableItem(Mencionable usuario, bool invitado, Action alCambiar)
        {
            Clave = usuario.Clave?.Trim();
            Nombre = string.IsNullOrWhiteSpace(usuario.Nombre) ? Clave : usuario.Nombre.Trim();
            _invitado = invitado;
            _alCambiar = alCambiar;
        }

        public string Clave { get; }
        public string Nombre { get; }

        private bool _invitado;
        public bool Invitado
        {
            get => _invitado;
            set
            {
                if (SetProperty(ref _invitado, value))
                {
                    _alCambiar?.Invoke();
                }
            }
        }
    }

    /// <summary>
    /// NestoAPI#936: el selector de invitados a una sugerencia privada. El mismo al crearla (cuadro de «Sugerir una mejora») y al
    /// cambiarlos después (en la propia sugerencia). Los usuarios se piden una sola vez, al abrirlo. Si la API todavía no
    /// admite invitados no hay ninguno que enseñar y el selector no se ve.
    /// </summary>
    public class SelectorInvitadosNovedades : ObservableObject
    {
        internal const string TEXTO_NINGUNO = "Sin invitados";

        private readonly INovedadesService _servicio;
        private readonly string _ambito;
        private List<InvitableItem> _todos = new List<InvitableItem>();
        private bool _leidos;
        private Task _carga;

        public SelectorInvitadosNovedades(INovedadesService servicio, string ambito = null)
        {
            _servicio = servicio;
            _ambito = ambito;
        }

        /// <summary>Los que casan con <see cref="Filtro"/>, por orden alfabético (sin tildes ni mayúsculas, como las @menciones).</summary>
        public List<InvitableItem> Visibles
        {
            get
            {
                string buscado = Menciones.Normalizar(Filtro);
                return _todos.Where(t => Menciones.Normalizar(t.Nombre).Contains(buscado)).ToList();
            }
        }

        private string _filtro;
        public string Filtro
        {
            get => _filtro;
            set
            {
                if (SetProperty(ref _filtro, value))
                {
                    OnPropertyChanged(nameof(Visibles));
                }
            }
        }

        public bool HayUsuarios => _todos.Count > 0;

        private string _aviso;
        /// <summary>Si no se ha podido leer a quién se puede invitar (se reintenta al volver a abrirlo).</summary>
        public string Aviso
        {
            get => _aviso;
            private set
            {
                if (SetProperty(ref _aviso, value))
                {
                    OnPropertyChanged(nameof(HayAviso));
                }
            }
        }
        public bool HayAviso => !string.IsNullOrWhiteSpace(Aviso);

        /// <summary>Las claves de los marcados, también las que esconde el filtro.</summary>
        public List<string> Claves => _todos.Where(t => t.Invitado).Select(t => t.Clave).ToList();

        /// <summary>«Invitados: Alfredo y Laura».</summary>
        public string TextoElegidos => Claves.Count == 0 ? TEXTO_NINGUNO : "Invitados: " + NombresElegidos;
        public string NombresElegidos => Nombres(_todos.Where(t => t.Invitado).Select(t => t.Nombre));

        internal static string Nombres(IEnumerable<string> nombres)
            => ContextoPerfilesNovedades.Unir((nombres ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList());

        /// <summary>
        /// Pide los usuarios (una vez) y marca <paramref name="marcados"/>; los que ya no se puedan invitar siguen saliendo, para poder
        /// quitarlos. Sin <paramref name="marcados"/> se conserva lo que hubiera. Nunca lanza.
        /// </summary>
        public async Task Cargar(IEnumerable<Mencionable> marcados = null)
        {
            if (!_leidos)
            {
                if (_carga == null || _carga.IsCompleted)
                {
                    _carga = LeerUsuarios();
                }
                await _carga;
            }
            if (marcados == null || !_leidos)
            {
                return;
            }
            List<Mencionable> actuales = marcados.Where(m => !string.IsNullOrWhiteSpace(m?.Clave)).ToList();
            foreach (InvitableItem usuario in _todos)
            {
                usuario.Invitado = actuales.Any(a => Igual(a.Clave, usuario.Clave));
            }
            List<Mencionable> queFaltan = actuales.Where(a => !_todos.Any(t => Igual(a.Clave, t.Clave))).ToList();
            if (queFaltan.Count > 0)
            {
                Poner(_todos.Concat(queFaltan.Select(f => new InvitableItem(f, true, NotificarElegidos))));
            }
        }

        private async Task LeerUsuarios()
        {
            if (_servicio == null)
            {
                return;
            }
            Aviso = null;
            try
            {
                List<Mencionable> usuarios = await _servicio.LeerInvitables(_ambito) ?? new List<Mencionable>();
                Poner(usuarios.Where(u => !string.IsNullOrWhiteSpace(u?.Clave)).Select(u => new InvitableItem(u, false, NotificarElegidos)));
                _leidos = true;
            }
            catch (Exception ex)
            {
                Aviso = ex.Message;
            }
        }

        private void Poner(IEnumerable<InvitableItem> usuarios)
        {
            _todos = usuarios.OrderBy(u => Menciones.Normalizar(u.Nombre), StringComparer.Ordinal).ToList();
            OnPropertyChanged(nameof(Visibles));
            OnPropertyChanged(nameof(HayUsuarios));
            NotificarElegidos();
        }

        public void Vaciar()
        {
            Filtro = null;
            foreach (InvitableItem usuario in _todos)
            {
                usuario.Invitado = false;
            }
        }

        private void NotificarElegidos() => OnPropertyChanged(nameof(TextoElegidos));

        private static bool Igual(string una, string otra) => string.Equals(una?.Trim(), otra?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
