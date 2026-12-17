using Nesto.Modulos.Cliente.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// Nesto#419: acceso por API al extracto de cliente. Sin EF en el cliente (Fase 1C).
    /// </summary>
    public interface IExtractoClienteService
    {
        /// <summary>Movimientos PENDIENTES del cliente (ImportePdte != 0), que es lo que
        /// interesa para liquidar. GET api/ExtractosCliente?cliente=</summary>
        Task<List<ExtractoClienteModel>> LeerExtractoPendiente(string cliente);

        /// <summary>NestoAPI#876 (27/11/26): como el anterior; con <paramref name="incluirEquivalentes"/>, también lo pendiente de sus
        /// fichas equivalentes (cada movimiento dice de qué ficha es en Cliente). GET api/ExtractosCliente?cliente=&amp;incluirEquivalentes=true</summary>
        Task<List<ExtractoClienteModel>> LeerExtractoPendiente(string cliente, bool incluirEquivalentes);

        /// <summary>Sugerencia 1714 (17/12/26): lo pendiente y, además, los movimientos ya liquidados desde <paramref name="liquidadosDesde"/>
        /// (la API pone el tope: 24 meses atrás y los 500 más recientes). GET api/ExtractosCliente?cliente=&amp;incluirLiquidados=true&amp;liquidadosDesde=</summary>
        Task<List<ExtractoClienteModel>> LeerExtractoConLiquidados(string cliente, bool incluirEquivalentes, DateTime liquidadosDesde);

        /// <summary>Liquida dos movimientos (NestoAPI#333, prdLiquidar con validaciones
        /// adelantadas server-side). Lanza Exception con el motivo legible si no se puede.</summary>
        Task<ResultadoLiquidacionModel> LiquidarEfectos(string empresa, int origen, int destino);

        /// <summary>Sugerencia 1714: deshace una liquidación del movimiento (POST api/ExtractosCliente/Desliquidar). Con
        /// <paramref name="ensayo"/>, solo dice qué se desharía. Lanza Exception con el motivo legible si no se puede.</summary>
        Task<ResultadoDesliquidarModel> Desliquidar(string empresa, int movimiento, int? con, bool ensayo);

        /// <summary>Nesto#478: PDF de una factura (GET api/Facturas?empresa&amp;numeroFactura). Lanza
        /// Exception con el motivo legible si la API no la puede servir.</summary>
        Task<byte[]> DescargarFacturaPdf(string empresa, string numeroFactura);
    }
}
