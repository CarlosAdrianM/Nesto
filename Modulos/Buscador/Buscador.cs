using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;
using Nesto.Modulos.Buscador.Views;
using System;

namespace Nesto.Modulos.Buscador
{
    /// <summary>
    /// Buscador asesor y su juego (Carlos 18/12/26): la pantalla principal convertida en una barra de búsqueda (pantallas y
    /// productos al escribir; Intro pregunta al asesor), la pestaña «Asesor» con la conversación y el juego de puntos dentro de ella.
    /// Solo para quien puede usar el asesor (<c>GET api/Buscador/Asesor/Puede</c>); los demás no ven nada distinto.
    /// </summary>
    public class Buscador : IModuloNesto, IBuscadorAsesor
    {
        public void Registrar(IRegistroNesto registro)
        {
            registro.Vista<AsesorView>(InicioAsesorViewModel.VISTA_ASESOR);
            registro.Singleton<IServicioAsesor>(r => new ServicioAsesor(r.Resolver<IClienteApiFactory>()));
            registro.Singleton<EstadoAsesor>(r => new EstadoAsesor(r.Resolver<IServicioAsesor>()));
            // Punto 7 del contrato: los pasos en vivo por la conexión de SignalR de la campana; sin ella, texto fijo
            registro.Singleton<IPasosAsesorEnVivo>(r =>
                r.Resolver<IAvisosEnTiempoReal>() is IPasosAsesorTiempoReal fuente
                    ? new PasosAsesorPorSignalR(fuente)
                    : new SinPasosAsesorEnVivo());
            registro.Singleton<InicioAsesorViewModel>(r => new InicioAsesorViewModel(
                r.Resolver<IServicioAsesor>(),
                r.Resolver<EstadoAsesor>(),
                r.Resolver<IServicioNavegacion>(),
                () => r.Resolver<IServicioCinta>().Catalogo,
                r.Resolver<ServicioBusquedaProductos>(),
                RegistrarError(r),
                null,
                r.Resolver<IServicioVideosAsesor>(),
                r.Resolver<IAbridorEnlaces>()));
            // Los vídeo-protocolos en la barra (api/Videos/Buscar) y, si la pestaña «Vídeos» no se puede abrir, el navegador
            registro.Singleton<IServicioVideosAsesor>(r => new ServicioVideosAsesor(r.Resolver<IClienteApiFactory>()));
            registro.Singleton<IAbridorEnlaces>(r => new AbridorEnlacesNavegador());
            registro.Transitorio<AsesorViewModel>();
            // Supervisión del juego (Dirección e Informática): el mismo servicio, otra cara
            registro.Vista<GestionAsesorView>(InicioAsesorViewModel.VISTA_GESTION);
            registro.Singleton<IServicioGestionAsesor>(r => r.Resolver<IServicioAsesor>() as IServicioGestionAsesor
                ?? new ServicioAsesor(r.Resolver<IClienteApiFactory>()));
            registro.Transitorio<GestionAsesorViewModel>();

            registro.Transitorio<BuscadorMenuBar>();
            registro.Transitorio<BuscadorMenuBarViewModel>();
        }

        public void Inicializar(IResolutorNesto resolutor)
        {
            var view = resolutor.Resolver<BuscadorMenuBar>();
            if (view != null)
            {
                resolutor.Resolver<IServicioCinta>().AnadirMenu(view);
            }
        }

        private static Action<Exception, string> RegistrarError(IResolutorNesto r)
            => (ex, contexto) =>
            {
                try
                {
                    _ = r.Resolver<IServicioRegistroErrores>().RegistrarErrorAsync(ex, contexto);
                }
                catch
                {
                    // El registro nunca rompe nada
                }
            };
    }

    public interface IBuscadorAsesor
    {
    }
}
