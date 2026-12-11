using Nesto.Modulos.Cajas.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Interfaces
{
    public interface IClientesService
    {
        Task<List<ExtractoClienteDTO>> LeerDeudas(string cliente);

        /// <summary>19/11/26: las reservas de eventos sin pagar del cliente (todos sus contactos), cobrables en Cajas.</summary>
        Task<List<ReservaEventoCaja>> LeerReservasEventoSinPagar(string cliente);

        /// <summary>19/11/26: cobra la señal de la reserva (cobro en caja, pagada, factura del curso y cupón).</summary>
        Task<ResultadoCobroReservaEventoCaja> CobrarReservaEvento(int inscripcionId, CobroReservaEventoCaja cobro);

        // «Pago de un efecto liquidado» (Carlos 11/12/26). Los errores llegan como CobrosApiException (estado, error.code y su mensaje).

        /// <summary>GET api/Cobros/EfectosLiquidados?cliente=&amp;meses=: los efectos del cliente que ya figuran cobrados.</summary>
        Task<List<EfectoLiquidado>> LeerEfectosLiquidados(string cliente, int meses = 3);

        /// <summary>POST api/Cobros/EfectoLiquidado (ensayo o real, según <see cref="CobroEfectoLiquidadoPeticion.Ensayo"/>).</summary>
        Task<CobroEfectoLiquidadoRespuesta> CobrarEfectoLiquidado(CobroEfectoLiquidadoPeticion peticion);

        /// <summary>GET api/Cobros/Reservados?estado=: los cobros reservados a un recibo girado (estado vacío: los de la API por defecto).</summary>
        Task<List<CobroReservado>> LeerCobrosReservados(string estado);

        /// <summary>POST api/Cobros/Reservados/{id}/Liberar?ensayo=&amp;motivo=: devuelve la reserva (en el real, con Estado = «Liberado»).</summary>
        Task<CobroReservado> LiberarCobroReservado(int id, bool ensayo, string motivo);
    }
}
