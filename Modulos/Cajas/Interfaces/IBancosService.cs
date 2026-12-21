using Nesto.Models;
using Nesto.Modulos.Cajas.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Interfaces
{
    public interface IBancosService
    {
        Task<ContenidoCuaderno43> CargarFicheroCuaderno43(string contenidoFichero);
        Task<List<MovimientoTPV>> CargarFicheroTarjetas(string contenidoFichero);
        Task<int> CrearPunteo(int? apunteBancoId, int? apunteContabilidadId, decimal importePunteo, string simboloPunteo, int? grupoPunteo = null);
        Task<List<ApunteBancarioDTO>> LeerApuntesBanco(string empresa, string codigo, DateTime fechaDesde, DateTime fechaHasta);
        Task<BancoDTO> LeerBanco(string empresa, string codigo);
        Task<BancoDTO> LeerBanco(string entidad, string oficina, string numeroCuenta);
        Task<List<MovimientoTPV>> LeerMovimientosTPV(DateTime fechaCaptura, string tipoDatafono);
        Task<ObservableCollection<PrepagoDTO>> LeerPrepagosPendientes(decimal importe);
        Task<int> NumeroRecibosRemesa(string remesa);
        Task<decimal> SaldoBancoFinal(string entidad, string oficina, string cuenta, DateTime fecha);
        Task<decimal> SaldoBancoInicial(string entidad, string oficina, string cuenta, DateTime fecha);


        // Cuando exista un servicio de proveedores hay que mover estos métodos
        Task<string> LeerProveedorPorNif(string nifProveedor); // cuando exista el servicio de proveedores tendrá que devolver ProveedorDTO
        Task<string> LeerProveedorPorNombre(string nombreProveedor); // cuando exista el servicio de proveedores tendrá que devolver ProveedorDTO
        Task<ExtractoProveedorDTO> PagoPendienteUnico(string proveedor, decimal importe); // devuelve nº orden de ExtractoProveedor
        /// <summary>GET api/Bancos/SubvencionExpediente: datos para contabilizar el cobro de una subvención de curso de la Comunidad de Madrid.</summary>
        Task<SubvencionExpedienteDTO> LeerSubvencionExpediente(string empresa, string expediente, decimal importe);
        /// <summary>GET api/Bancos/PagoMetaPendiente: la factura de Meta pendiente de ese importe cerca de esa fecha (solo lectura).</summary>
        Task<PagoMetaPendienteDTO> LeerPagoMetaPendiente(decimal importe, DateTime fecha, string empresa = null);
        /// <summary>GET api/Bancos/EmbargoNominaPendiente: el embargo de nómina de la 46500004 sin saldar de ese importe cerca de esa fecha (solo lectura).</summary>
        Task<EmbargoNominaPendienteDTO> LeerEmbargoNominaPendiente(decimal importe, DateTime fecha, string empresa = null);

        // Cuando exista un servicio de extracto de proveedor hay que mover estos
        Task<List<ExtractoProveedorDTO>> LeerExtractoProveedorAsiento(string empresa, int asiento);

        // Cuando exista un servicio de extracto de cliente hay que mover estos
        Task<List<ExtractoClienteDTO>> LeerExtractoClienteAsiento(string empresa, int asiento);

        // Conciliación bancaria
        Task<ConciliacionEliminadaDTO> DeshacerUltimaConciliacion();
        Task<List<ConciliacionEliminadaDTO>> DeshacerConciliacionPorApunte(int apunteContabilidadId);
    }
}
