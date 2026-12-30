using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Models.ReglasContabilizacion
{
    internal class ReglaPagoProveedor : IReglaIdentificaProveedor
    {
        private readonly IBancosService _bancosService;

        public string Nombre => "Pago a proveedor";

        public ReglaPagoProveedor(IBancosService bancosService)
        {
            _bancosService = bancosService;
        }

        public ReglaContabilizacionResponse ApuntesContabilizar(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad, BancoDTO banco)
        {
            // Nesto#502: sale solo del movimiento del banco; no hace falta ningún apunte de contabilidad seleccionado
            if (apuntesBancarios is null || !apuntesBancarios.Any())
            {
                return new ReglaContabilizacionResponse();
            }
            var apunteBancario = apuntesBancarios.First();

            string proveedor = null;
            ExtractoProveedorDTO pagoPendiente;
            var registros = apunteBancario.RegistrosConcepto;

            if (EsPagoNacional(apunteBancario))
            {
                // Buscar proveedor en registro 2, y si no se encuentra, en registro 3
                if (registros.Count > 2 && registros[2]?.Concepto != null)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNombre(registros[2].Concepto)).GetAwaiter().GetResult();
                }
                if (string.IsNullOrEmpty(proveedor) && registros.Count > 3 && registros[3]?.Concepto != null)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNombre(registros[3].Concepto)).GetAwaiter().GetResult();
                }
                pagoPendiente = Task.Run(async () => await _bancosService.PagoPendienteUnico(proveedor, apunteBancario.ImporteMovimiento)).GetAwaiter().GetResult();
            }
            else if (EsReciboDomiciliado(apunteBancario))
            {
                if (registros.Count > 1 && registros[1]?.Concepto != null && registros[1].Concepto.Length >= 16)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNif(registros[1].Concepto.Substring(7, 9))).GetAwaiter().GetResult();
                }
                pagoPendiente = Task.Run(async () => await _bancosService.PagoPendienteUnico(proveedor, apunteBancario.ImporteMovimiento)).GetAwaiter().GetResult();
            }
            else if (EsTransferenciaInternacional(apunteBancario))
            {
                // Buscar proveedor en registro 2, y si no se encuentra, en registro 3
                if (registros.Count > 2 && registros[2]?.Concepto != null)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNombre(registros[2].Concepto.Trim())).GetAwaiter().GetResult();
                }
                if (string.IsNullOrEmpty(proveedor) && registros.Count > 3 && registros[3]?.Concepto != null)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNombre(registros[3].Concepto.Trim())).GetAwaiter().GetResult();
                }
                Regex regex = new(@"invoice\s*(nº|)\s+(\b\w+\b)", RegexOptions.IgnoreCase);
                var match = apunteBancario.RegistrosConcepto?
                    .Where(r => r != null && r.ConceptoCompleto != null)
                    .Select(r => regex.Match(r.ConceptoCompleto))
                    .FirstOrDefault(m => m.Success);

                string documentoProveedor;
                if (match != null && match.Success)
                {
                    documentoProveedor = match.Groups[2].Value;
                }
                else
                {
                    return new ReglaContabilizacionResponse(); // comprobar en EsContabilizable
                }
                pagoPendiente = new ExtractoProveedorDTO()
                {
                    Proveedor = proveedor,
                    Contacto = "0",
                    DocumentoProveedor = documentoProveedor,
                    Documento = documentoProveedor.Length > 10
                                ? documentoProveedor[^10..]
                                : documentoProveedor,
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                };
            }
            else
            {
                throw new Exception("No se puede contabilizar el pago único del proveedor");
            }

            if (string.IsNullOrEmpty(proveedor))
            {
                throw new Exception("No se encuentra el proveedor");
            }

            if (pagoPendiente is null)
            {
                throw new Exception("No hay pagos pendientes de ese proveedor por ese importe");
            }

            ReglaContabilizacionResponse response = new()
            {
                Lineas = [CrearLineaPago(pagoPendiente, apunteBancario, banco)]
            };

            return response;
        }

        /// <summary>
        /// La línea del pago de una factura de proveedor pendiente, contra el banco. La comparte la regla de Meta
        /// (<see cref="ReglaPagoMeta"/>, Carlos 09/12/26) para que los dos pagos se contabilicen igual.
        /// </summary>
        internal static PreContabilidadDTO CrearLineaPago(ExtractoProveedorDTO pagoPendiente, ApunteBancarioDTO apunteBancario, BancoDTO banco)
        {
            var linea1 = BancosViewModel.CrearPrecontabilidadDefecto();
            linea1.Diario = "_ConcBanco";
            linea1.TipoApunte = Constantes.TiposApunte.PAGO;
            linea1.TipoCuenta = Constantes.TiposCuenta.PROVEEDOR;
            linea1.Cuenta = pagoPendiente.Proveedor;
            linea1.Contacto = pagoPendiente.Contacto;
            linea1.Concepto = $"N/Pago S/Fra.{pagoPendiente.DocumentoProveedor}";
            if (!string.IsNullOrWhiteSpace(pagoPendiente.Documento) && pagoPendiente.Documento != pagoPendiente.DocumentoProveedor)
            {
                linea1.Concepto += $" - {pagoPendiente.Documento}";
            }
            linea1.Documento = pagoPendiente.Documento;
            linea1.FacturaProveedor = pagoPendiente.DocumentoProveedor;
            linea1.Fecha = new DateOnly(apunteBancario.FechaOperacion.Year, apunteBancario.FechaOperacion.Month, apunteBancario.FechaOperacion.Day);
            linea1.FechaVto = new DateOnly(apunteBancario.FechaOperacion.Year, apunteBancario.FechaOperacion.Month, apunteBancario.FechaOperacion.Day);
            linea1.Delegacion = pagoPendiente.Delegacion;
            linea1.FormaVenta = pagoPendiente.FormaVenta;
            linea1.FormaPago = Constantes.FormasPago.TRANSFERENCIA;
            linea1.Debe = apunteBancario.ImporteMovimiento < 0 ? -apunteBancario.ImporteMovimiento : 0;
            linea1.Haber = apunteBancario.ImporteMovimiento > 0 ? apunteBancario.ImporteMovimiento : 0;
            if (pagoPendiente.Id != 0)
            {
                linea1.Liquidado = pagoPendiente.Id;
            }
            linea1.Contrapartida = banco.CuentaContable;
            return linea1;
        }


        public bool EsContabilizable(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad)
            => EsContabilizable(apuntesBancarios, apuntesContabilidad, out _);

        public bool EsContabilizable(IEnumerable<ApunteBancarioDTO> apuntesBancarios, IEnumerable<ContabilidadDTO> apuntesContabilidad, out ProveedorDeRegla? proveedorEncontrado)
        {
            proveedorEncontrado = null;
            if (apuntesBancarios is null || !apuntesBancarios.Any())
            {
                return false;
            }
            var apunteBancario = apuntesBancarios.First();

            string proveedor = null;
            bool liquidacionObligatoria = true;
            var registros = apunteBancario.RegistrosConcepto;

            if (EsPagoNacional(apunteBancario))
            {
                // Buscar proveedor en registro 2, y si no se encuentra, en registro 3
                if (registros.Count > 2 && registros[2]?.Concepto != null)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNombre(registros[2].Concepto)).GetAwaiter().GetResult();
                }
                if (string.IsNullOrEmpty(proveedor) && registros.Count > 3 && registros[3]?.Concepto != null)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNombre(registros[3].Concepto)).GetAwaiter().GetResult();
                }
            }
            else if (EsReciboDomiciliado(apunteBancario))
            {
                if (registros.Count > 1 && registros[1]?.Concepto != null && registros[1].Concepto.Length >= 16)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNif(registros[1].Concepto.Substring(7, 9))).GetAwaiter().GetResult();
                }
            }
            else if (EsTransferenciaInternacional(apunteBancario))
            {
                // Buscar proveedor en registro 2, y si no se encuentra, en registro 3
                if (registros.Count > 2 && registros[2]?.Concepto != null)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNombre(registros[2].Concepto.Trim())).GetAwaiter().GetResult();
                }
                if (string.IsNullOrEmpty(proveedor) && registros.Count > 3 && registros[3]?.Concepto != null)
                {
                    proveedor = Task.Run(async () => await _bancosService.LeerProveedorPorNombre(registros[3].Concepto.Trim())).GetAwaiter().GetResult();
                }
                liquidacionObligatoria = false;
            }
            else
            {
                return false;
            }

            if (string.IsNullOrEmpty(proveedor))
            {
                return false;
            }

            // La API busca al proveedor y su efecto pendiente solo en la empresa 1; si el efecto dice la suya, manda esa
            string empresa = Constantes.Empresas.EMPRESA_DEFECTO;
            if (liquidacionObligatoria)
            {
                ExtractoProveedorDTO pagoPendiente = Task.Run(async () => await _bancosService.PagoPendienteUnico(proveedor, apunteBancario.ImporteMovimiento)).GetAwaiter().GetResult();
                if (pagoPendiente is null)
                {
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(pagoPendiente.Empresa))
                {
                    empresa = pagoPendiente.Empresa.Trim();
                }
            }
            else
            {
                Regex regex = new(@"invoice\s*(nº|)\s+(\b\w+\b)", RegexOptions.IgnoreCase);

                bool existeMatch = apunteBancario.RegistrosConcepto != null &&
                                   apunteBancario.RegistrosConcepto
                                       .Where(r => r != null && r.ConceptoCompleto != null)
                                       .Any(r => regex.IsMatch(r.ConceptoCompleto));

                if (!existeMatch)
                {
                    return false;
                }
            }

            proveedorEncontrado = new ProveedorDeRegla(empresa, proveedor.Trim());
            return true;
        }

        private static bool EsPagoNacional(ApunteBancarioDTO apunteBancario)
        {
            return (
                (apunteBancario.ConceptoComun == "99" && apunteBancario.ConceptoPropio == "067") ||
                (apunteBancario.ConceptoComun == "04" && apunteBancario.ConceptoPropio == "002")
            ) &&
            apunteBancario.RegistrosConcepto != null &&
            // Carlos 18/12/26 (apunte 16410, GRUPO VICTORIA, «Pedido VID74591 libros…»): el texto libre de la transferencia no siempre
            // dice «pago» (26 de los 45 cargos de este tipo desde octubre no lo dicen). Si es un CARGO, basta: después se exige
            // igualmente reconocer al proveedor por su nombre y que tenga UN efecto pendiente de ese importe exacto.
            (apunteBancario.ImporteMovimiento < 0 ||
             apunteBancario.RegistrosConcepto.Any(r =>
                r != null &&
                r.Concepto != null &&
                r.Concepto.ToLower().Contains("pago")
            ));
        }

        private static bool EsReciboDomiciliado(ApunteBancarioDTO apunteBancario)
        {
            return apunteBancario.ConceptoComun == "03" &&
                            (apunteBancario.ConceptoPropio == "038" || apunteBancario.ConceptoPropio == "005" || apunteBancario.ConceptoPropio == "006" || apunteBancario.ConceptoPropio == "046") &&
                            apunteBancario.RegistrosConcepto != null &&
                            apunteBancario.RegistrosConcepto.Any() &&
                            apunteBancario.RegistrosConcepto[0] != null &&
                            apunteBancario.RegistrosConcepto[0].Concepto.ToLower().StartsWith("core");
        }

        private static bool EsTransferenciaInternacional(ApunteBancarioDTO apunteBancario)
        {
            return apunteBancario.ConceptoComun == "04" &&
                   apunteBancario.ConceptoPropio == "002" &&
                   apunteBancario.RegistrosConcepto != null &&
                   apunteBancario.RegistrosConcepto.Any(r =>
                       r != null &&
                       !string.IsNullOrWhiteSpace(r.Concepto) &&
                       r.ConceptoCompleto.Trim().ToLower().StartsWith("invoice"));
        }
    }
}
