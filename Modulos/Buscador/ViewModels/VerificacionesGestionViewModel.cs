using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.ViewModels
{
    public class VerificacionFilaViewModel
    {
        public VerificacionFilaViewModel(VerificacionModel modelo)
        {
            Modelo = modelo ?? new VerificacionModel();
            Votos = (Modelo.Votos ?? new List<VotoVerificadoModel>()).Where(v => v != null)
                .Select(v => $"{v.Usuario?.Trim()}: {ReglasVerificacion.TextoVoto(v.Voto)}"
                    + (string.IsNullOrWhiteSpace(v.Motivo) ? string.Empty : $". «{v.Motivo.Trim()}»")
                    + (v.Fecha.HasValue ? $" ({v.Fecha.Value:dd/MM/yyyy})" : string.Empty)).ToList();
        }

        public VerificacionModel Modelo { get; }
        public string Pregunta => Modelo.Pregunta?.Trim() ?? string.Empty;
        public string Respuesta => Modelo.Respuesta?.Trim() ?? string.Empty;
        public bool Seguridad => Modelo.Seguridad;
        public IReadOnlyList<string> Votos { get; }

        /// <summary>«En revisión por votos · 30/12/2026 · preguntada el 29/12/2026».</summary>
        public string TextoEstado => string.Join(" · ", new[]
        {
            (ReglasVerificacion.TextoEstado(Modelo.Estado) + " " + ReglasGestionAsesor.TextoDecididaPor(Modelo.DecididaPor)).Trim(),
            Modelo.FechaEstado?.ToString("dd/MM/yyyy"),
            Modelo.FechaPregunta.HasValue ? $"preguntada el {Modelo.FechaPregunta.Value:dd/MM/yyyy}" : null
        }.Where(t => !string.IsNullOrEmpty(t)));
    }

    /// <summary>
    /// Pestaña «Respuestas verificadas» (Carlos 30/12/26), de solo lectura: cuántas respuestas a dudas han dado por buenas los compañeros o la
    /// directora técnica y, con sus votos y motivos, las que están en revisión (o las de otro estado).
    /// </summary>
    public class VerificacionesGestionViewModel : PestanaGestionViewModel
    {
        private readonly IServicioGestionAsesor _servicio;
        private OpcionFiltro _filtro;
        private ResumenVerificacionesModel _resumen;
        private bool _noDisponible;

        public VerificacionesGestionViewModel(IServicioGestionAsesor servicio, Action<AsesorApiException> anotar) : base(anotar)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            Filtros = new[] { "EnRevision", "Incorrecta", "Confirmada", "VerificadaPorCompaneros" }
                .Select(e => new OpcionFiltro(e, ReglasVerificacion.TextoEstado(e))).ToList();
            _filtro = Filtros[0];
        }

        public IReadOnlyList<OpcionFiltro> Filtros { get; }

        public OpcionFiltro Filtro
        {
            get => _filtro;
            set
            {
                if (value != null && SetProperty(ref _filtro, value))
                {
                    _ = CargarAsync();
                }
            }
        }

        public ObservableCollection<VerificacionFilaViewModel> Filas { get; } = new ObservableCollection<VerificacionFilaViewModel>();

        public bool SinFilas => Cargada && !_noDisponible && Filas.Count == 0 && string.IsNullOrEmpty(Error);
        public string TextoPorcentaje => ReglasVerificacion.TextoPorcentaje(_resumen);
        public string TextoResumen => ReglasVerificacion.TextoResumen(_resumen);

        /// <summary>Lo que hay que saber antes de mirar las cifras: que la API no lo tiene o que está apagado.</summary>
        public string TextoAviso => _noDisponible ? ReglasVerificacion.TEXTO_NO_DISPONIBLE
            : _resumen != null && !_resumen.Encendido ? ReglasVerificacion.TEXTO_APAGADO : string.Empty;

        public override async Task CargarAsync()
        {
            string estado = _filtro.Valor;
            Cargando = true;
            Error = null;
            _noDisponible = false;
            try
            {
                ResumenVerificacionesModel resumen = await _servicio.ResumenVerificaciones();
                List<VerificacionModel> filas = await _servicio.Verificaciones(estado);
                if (estado != _filtro.Valor)
                {
                    return; // ha cambiado el filtro mientras tanto: manda la carga nueva
                }
                _resumen = resumen;
                Filas.Clear();
                foreach (VerificacionModel fila in (filas ?? new List<VerificacionModel>()).Where(f => f != null))
                {
                    Filas.Add(new VerificacionFilaViewModel(fila));
                }
            }
            catch (AsesorApiException ex) when (ex.VerificacionesNoDisponibles)
            {
                _noDisponible = true;
                _resumen = null;
                Filas.Clear();
            }
            catch (AsesorApiException ex)
            {
                Filas.Clear();
                Fallo(ex);
            }
            finally
            {
                Cargando = false;
                Cargada = true;
                OnPropertyChanged(nameof(SinFilas));
                OnPropertyChanged(nameof(TextoPorcentaje));
                OnPropertyChanged(nameof(TextoResumen));
                OnPropertyChanged(nameof(TextoAviso));
            }
        }
    }
}
