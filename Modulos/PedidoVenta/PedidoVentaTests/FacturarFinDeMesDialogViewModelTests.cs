using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PedidoVenta.Models.Facturas;
using Nesto.Modulos.PedidoVenta.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// NestoAPI#727 y sugerencia 1522 (fin de mes del 30/11/26, Alfredo): la pantalla «Facturar fin de mes» enseña la vista previa
    /// de las empresas 1 y 3 antes de facturar; se marca qué se factura, se excluyen clientes, se juntan o separan los contactos
    /// de un cliente, el grupo que supera el plazo legal de 60 días no se factura sin aceptarlo y, al facturar, una llamada por
    /// empresa con los grupos confirmados (Clave y Huella).
    /// </summary>
    [TestClass]
    public class FacturarFinDeMesDialogViewModelTests
    {
        private IConfiguracion configuracion;
        private IServicioDialogos dialogos;
        private IServicioFacturacionRutas servicio;
        private IAbridorPedidos abridor;
        private readonly List<FacturarFinDeMesRequestDTO> previasPedidas = new();
        private readonly List<FacturarFinDeMesRequestDTO> facturasPedidas = new();

        [TestInitialize]
        public void Inicializar()
        {
            configuracion = A.Fake<IConfiguracion>();
            dialogos = A.Fake<IServicioDialogos>();
            servicio = A.Fake<IServicioFacturacionRutas>();
            abridor = A.Fake<IAbridorPedidos>();
            previasPedidas.Clear();
            facturasPedidas.Clear();
            A.CallTo(() => configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)).Returns(true);
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._))
                .Invokes((FacturarFinDeMesRequestDTO r) => facturasPedidas.Add(r))
                .Returns(Task.FromResult(new ResultadoFacturacionFinDeMesDTO()));
        }

        private FacturarFinDeMesDialogViewModel Crear() => new(configuracion, dialogos, servicio, abridor);

        private void Confirma(bool respuesta)
        {
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(respuesta);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(respuesta);
        }

        private static GrupoPreviaFinDeMesDTO Grupo(string empresa, string cliente, string contacto, decimal total, int pedido, params int[] albaranes) => new()
        {
            Clave = $"{empresa}|{cliente}|{contacto}|G21",
            Huella = $"h{cliente}{contacto}",
            Empresa = empresa,
            Cliente = cliente,
            Contacto = contacto,
            ContactosIncluidos = new List<string> { contacto },
            Nombre = $"Cliente {cliente}",
            PedidoDestino = pedido,
            BaseImponible = Math.Round(total / 1.21m, 2),
            Total = total,
            FormaPago = "RCB",
            PlazosPago = "1/30",
            Pedidos = new List<PedidoPreviaFinDeMesDTO>
            {
                new() { Pedido = pedido, Contacto = contacto, Albaranes = albaranes.ToList(), Lineas = 3, BaseImponible = Math.Round(total / 1.21m, 2), Total = total }
            }
        };

        private static GrupoPreviaFinDeMesDTO QueSupera(GrupoPreviaFinDeMesDTO grupo)
        {
            grupo.PlazoLegal = new PlazoLegalFinDeMesDTO
            {
                Calculable = true,
                Supera = true,
                DiasMaximos = 60,
                AlbaranMasAntiguo = 732380,
                Dias = 75,
                DiasDeExceso = 15,
                FechaEntregaMasAntigua = new DateTime(2026, 10, 2),
                UltimoVencimiento = new DateTime(2026, 12, 16),
                Vencimientos = new List<DateTime> { new(2026, 11, 16), new(2026, 12, 16) },
                FormaPago = "RCB",
                PlazosPago = "2/30/60",
                Texto = "Del 02/10 al 16/12 van 75 días: 15 de más."
            };
            return grupo;
        }

        private static GrupoPreviaFinDeMesDTO SinCompletar(GrupoPreviaFinDeMesDTO grupo, int lineas = 3)
        {
            grupo.SinCompletar = true;
            grupo.PedidosSinCompletar = new List<PedidoSinCompletarFinDeMesDTO> { new() { Pedido = grupo.PedidoDestino, LineasPendientes = lineas } };
            return grupo;
        }

        private void PreviaDeUnaEmpresa(params GrupoPreviaFinDeMesDTO[] grupos) =>
            PreviaDeDosEmpresas(empresa => empresa == "1" ? new PreviaFinDeMesDTO { Grupos = grupos.ToList() } : new PreviaFinDeMesDTO());

        /// <summary>La previa de cada empresa: la 1 con dos contactos del 2341 y el 15191; la 3 con el 40183.</summary>
        private void PreviaDeDosEmpresas(Func<string, PreviaFinDeMesDTO> porEmpresa = null)
        {
            porEmpresa ??= empresa => empresa == "1"
                ? new PreviaFinDeMesDTO
                {
                    Empresa = "1",
                    Grupos = new List<GrupoPreviaFinDeMesDTO>
                    {
                        Grupo("1", "2341", "0", 121m, 930001, 700001, 700002),
                        Grupo("1", "2341", "2", 242m, 930002, 700003),
                        Grupo("1", "15191", "0", 60.5m, 930003, 700004)
                    },
                    Saltados = new List<ClienteFinDeMesSaltadoDTO>
                    {
                        new() { Cliente = "27593", Pedidos = new List<int> { 929999 }, Motivo = "Con P.O. (PO-1): el fin de mes no los coge, van por «Agrupar por P.O.» (una factura por P.O.)." }
                    },
                    Avisos = new List<string> { "Falta la tabla de preferencias." }
                }
                : new PreviaFinDeMesDTO
                {
                    Empresa = "3",
                    Grupos = new List<GrupoPreviaFinDeMesDTO> { Grupo("3", "40183", "0", 1000m, 930010, 700010) }
                };
            A.CallTo(() => servicio.PreviaFinDeMes(A<FacturarFinDeMesRequestDTO>._))
                .ReturnsLazily((FacturarFinDeMesRequestDTO r) =>
                {
                    previasPedidas.Add(r);
                    return Task.FromResult(porEmpresa(r.Empresa));
                });
        }

        private async Task<FacturarFinDeMesDialogViewModel> CargadoAsync()
        {
            var vm = Crear();
            await vm.ActualizarCommand.ExecuteAsync(null);
            return vm;
        }

        private static GrupoFinDeMesFila Fila(FacturarFinDeMesDialogViewModel vm, string empresa, string cliente, string contacto) =>
            vm.Grupos.Single(g => g.Empresa == empresa && g.Cliente == cliente && g.Contacto == contacto);

        // ---------- Vista previa ----------

        [TestMethod]
        public async Task Previa_PideLasDosEmpresasConLaFechaDeCorte_YLasEnseniaJuntas()
        {
            PreviaDeDosEmpresas();
            var vm = Crear();
            vm.FechaCorte = new DateTime(2026, 11, 30);

            await vm.ActualizarCommand.ExecuteAsync(null);

            CollectionAssert.AreEqual(new[] { "1", "3" }, previasPedidas.Select(p => p.Empresa).ToArray());
            Assert.IsTrue(previasPedidas.All(p => p.FechaCorte == "2026-11-30"));
            Assert.IsTrue(previasPedidas.All(p => p.ClientesExcluidos == null && p.GruposConfirmados == null));
            Assert.AreEqual(4, vm.Grupos.Count);
            Assert.AreEqual(4, vm.GruposVisibles.Count);
            Assert.IsTrue(vm.Grupos.All(g => g.Marcado && g.SeFactura), "por defecto, todo marcado");
            Assert.AreEqual(4, vm.GruposMarcados);
            Assert.AreEqual(5, vm.AlbaranesMarcados);
            Assert.AreEqual(1423.5m, vm.TotalMarcado);
            StringAssert.Contains(vm.TextoTotales, "Marcados 4 de 4 grupos · 5 albaranes");
            Assert.AreEqual(1, vm.SaltadosPrevia.Count);
            Assert.AreEqual("1", vm.SaltadosPrevia[0].Empresa, "la empresa de la petición si la API no la pone");
            Assert.AreEqual("Empresa 1: Falta la tabla de preferencias.", vm.AvisosPrevia.Single());
            Assert.IsTrue(vm.PreviaCargada);
            Assert.AreEqual(new DateTime(2026, 11, 30), vm.FechaCortePrevia);
            Assert.IsTrue(vm.FacturarFinDeMesCommand.CanExecute(null));
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Previa_DetalleDelGrupo_PagoYAlbaranes()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            GrupoFinDeMesFila fila = Fila(vm, "1", "2341", "0");
            Assert.AreEqual(2, fila.NumeroAlbaranes);
            Assert.AreEqual("RCB · 1/30", fila.TextoPago);
            Assert.AreEqual("700001, 700002", fila.Pedidos[0].TextoAlbaranes);
            Assert.AreEqual("1", fila.Pedidos[0].Empresa);
            Assert.IsTrue(fila.ClienteConVariosContactos, "el 2341 tiene dos contactos en el fin de mes");
            Assert.IsTrue(fila.PuedeCambiarModoContactos);
            Assert.IsFalse(Fila(vm, "1", "15191", "0").PuedeCambiarModoContactos, "con un solo contacto no hay nada que juntar");
        }

        [TestMethod]
        public async Task Previa_UnaEmpresaFalla_LaOtraSeEnseniaYSeDiceCualFallo()
        {
            PreviaDeDosEmpresas(empresa => empresa == "3"
                ? throw new InvalidOperationException("La facturación del fin de mes por la API está apagada.")
                : new PreviaFinDeMesDTO { Grupos = new List<GrupoPreviaFinDeMesDTO> { Grupo("1", "15191", "0", 60.5m, 930003, 700004) } });

            var vm = await CargadoAsync();

            Assert.AreEqual(1, vm.Grupos.Count);
            StringAssert.Contains(vm.MensajeError, "Empresa 3: La facturación del fin de mes por la API está apagada.");
            Assert.IsFalse(vm.EstaProcesando);
            Assert.IsFalse(vm.Ocupado);
        }

        [TestMethod]
        public async Task Filtros_PorEmpresaTextoYPlazoLegal()
        {
            PreviaDeDosEmpresas(empresa => new PreviaFinDeMesDTO
            {
                Grupos = empresa == "1"
                    ? new List<GrupoPreviaFinDeMesDTO> { Grupo("1", "2341", "0", 121m, 930001, 1), QueSupera(Grupo("1", "15191", "0", 60.5m, 930003, 2)) }
                    : new List<GrupoPreviaFinDeMesDTO> { Grupo("3", "40183", "0", 1000m, 930010, 3) }
            });
            var vm = await CargadoAsync();

            vm.FiltroEmpresa = "3";
            Assert.AreEqual("40183", vm.GruposVisibles.Single().Cliente);
            vm.FiltroEmpresa = FacturarFinDeMesDialogViewModel.TODAS_LAS_EMPRESAS;
            vm.FiltroTexto = "930001";
            Assert.AreEqual("2341", vm.GruposVisibles.Single().Cliente);
            vm.FiltroTexto = null;
            vm.SoloPlazoLegal = true;
            Assert.AreEqual("15191", vm.GruposVisibles.Single().Cliente);
            Assert.AreEqual(3, vm.Grupos.Count, "los filtros no quitan nada de lo que se factura");
        }

        // ---------- Marcar y excluir ----------

        [TestMethod]
        public async Task Desmarcar_CambiaLosTotales_YNoSeMandaEseGrupo()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            Fila(vm, "1", "2341", "2").Marcado = false;

            Assert.AreEqual(3, vm.GruposMarcados);
            Assert.AreEqual(1181.5m, vm.TotalMarcado);
            FacturarFinDeMesRequestDTO peticion = vm.ConstruirPeticion("1");
            CollectionAssert.AreEquivalent(new[] { "1|2341|0|G21", "1|15191|0|G21" }, peticion.GruposConfirmados.Select(g => g.Clave).ToArray());
            Assert.AreEqual("h23410", peticion.GruposConfirmados.Single(g => g.Clave == "1|2341|0|G21").Huella);
            Assert.IsNull(peticion.ClientesExcluidos);
            Assert.IsNull(peticion.PlazoLegalAceptado);
        }

        [TestMethod]
        public async Task ExcluirCliente_QuitaTodosSusGruposDeEsaEmpresa_YVaEnClientesExcluidos()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            vm.ExcluirClienteCommand.Execute(Fila(vm, "1", "2341", "2"));

            Assert.IsTrue(Fila(vm, "1", "2341", "0").ClienteExcluido);
            Assert.IsTrue(Fila(vm, "1", "2341", "2").ClienteExcluido);
            Assert.IsFalse(Fila(vm, "1", "2341", "0").SeFactura);
            Assert.AreEqual(2, vm.GruposMarcados);
            FacturarFinDeMesRequestDTO peticion = vm.ConstruirPeticion("1");
            CollectionAssert.AreEqual(new[] { "2341" }, peticion.ClientesExcluidos);
            CollectionAssert.AreEqual(new[] { "1|15191|0|G21" }, peticion.GruposConfirmados.Select(g => g.Clave).ToArray());
            Assert.IsNull(vm.ConstruirPeticion("3").ClientesExcluidos, "la exclusión es del cliente de esa empresa");

            vm.ExcluirClienteCommand.Execute(Fila(vm, "1", "2341", "0"));
            Assert.AreEqual(4, vm.GruposMarcados, "volver a incluirlo recupera lo marcado");
        }

        [TestMethod]
        public async Task Actualizar_ConservaLoMarcadoYLosExcluidos_YLosExcluidosNoSeMandanALaPrevia()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();
            Fila(vm, "1", "15191", "0").Marcado = false;
            vm.ExcluirClienteCommand.Execute(Fila(vm, "3", "40183", "0"));
            previasPedidas.Clear();

            await vm.ActualizarCommand.ExecuteAsync(null);

            Assert.IsTrue(previasPedidas.All(p => p.ClientesExcluidos == null), "si se mandaran, sus grupos desaparecerían y no se podrían volver a incluir");
            Assert.IsFalse(Fila(vm, "1", "15191", "0").Marcado);
            Assert.IsTrue(Fila(vm, "3", "40183", "0").ClienteExcluido);
            Assert.IsTrue(Fila(vm, "1", "2341", "0").Marcado);
        }

        [TestMethod]
        public async Task CambiarLaFechaDeCorte_DejaLaListaDesactualizada_HastaActualizar()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            vm.FechaCorte = DateTime.Today.AddDays(-1);

            Assert.IsTrue(vm.PreviaDesactualizada);
            Assert.IsFalse(vm.FacturarFinDeMesCommand.CanExecute(null));
            await vm.ActualizarCommand.ExecuteAsync(null);
            Assert.IsFalse(vm.PreviaDesactualizada);
            Assert.AreEqual(DateTime.Today.AddDays(-1), vm.FechaCortePrevia);
            Assert.IsTrue(vm.FacturarFinDeMesCommand.CanExecute(null));
        }

        // ---------- Plazo legal de 60 días ----------

        [TestMethod]
        public async Task PlazoLegal_ElQueSuperaNoSeMarcaSolo_NiSePuedeMarcarSinAceptarlo()
        {
            PreviaDeDosEmpresas(empresa => new PreviaFinDeMesDTO
            {
                Grupos = empresa == "1" ? new List<GrupoPreviaFinDeMesDTO> { QueSupera(Grupo("1", "2341", "0", 121m, 930001, 1)), Grupo("1", "15191", "0", 60.5m, 930003, 2) } : new()
            });
            var vm = await CargadoAsync();
            GrupoFinDeMesFila supera = Fila(vm, "1", "2341", "0");

            Assert.IsTrue(supera.SuperaPlazoLegal);
            Assert.AreEqual("Del 02/10 al 16/12 van 75 días: 15 de más.", supera.TextoPlazoLegal);
            Assert.IsFalse(supera.Marcado);
            Assert.IsFalse(supera.PuedeMarcarse);
            supera.Marcado = true;
            Assert.IsFalse(supera.Marcado, "sin aceptar el plazo legal, la casilla no se queda marcada");
            Assert.AreEqual(1, vm.GruposMarcados);
            StringAssert.Contains(vm.TextoPlazoLegal, "1 grupo supera el plazo legal de 60 días");
            CollectionAssert.AreEqual(new[] { "1|15191|0|G21" }, vm.ConstruirPeticion("1").GruposConfirmados.Select(g => g.Clave).ToArray());
            Assert.IsNull(vm.ConstruirPeticion("1").PlazoLegalAceptado);
        }

        [TestMethod]
        public async Task PlazoLegal_Aceptado_SeMarcaYVaEnPlazoLegalAceptado_ConSegundaConfirmacion()
        {
            Confirma(true);
            PreviaDeDosEmpresas(empresa => new PreviaFinDeMesDTO
            {
                Grupos = empresa == "1" ? new List<GrupoPreviaFinDeMesDTO> { QueSupera(Grupo("1", "2341", "0", 121m, 930001, 1)), Grupo("1", "15191", "0", 60.5m, 930003, 2) } : new()
            });
            var vm = await CargadoAsync();
            GrupoFinDeMesFila supera = Fila(vm, "1", "2341", "0");

            supera.PlazoLegalAceptado = true;

            Assert.IsTrue(supera.Marcado);
            Assert.AreEqual(2, vm.GruposMarcados);
            StringAssert.Contains(vm.TextoConfirmacionPlazoLegal(), "cliente 2341/0 Cliente 2341: Del 02/10 al 16/12 van 75 días: 15 de más.");
            StringAssert.Contains(vm.TextoConfirmacionPlazoLegal(), "Se avisará a Administración.");

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            FacturarFinDeMesRequestDTO enviada = facturasPedidas.Single();
            CollectionAssert.AreEqual(new[] { "1|2341|0|G21" }, enviada.PlazoLegalAceptado);
            Assert.AreEqual(2, enviada.GruposConfirmados.Count);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(FacturarFinDeMesDialogViewModel.TITULO, A<string>.That.Contains("Se avisará a Administración"), true))
                .MustHaveHappenedOnceExactly();

            supera.PlazoLegalAceptado = false;
            Assert.IsFalse(supera.Marcado, "quitar la aceptación lo desmarca");
        }

        [TestMethod]
        public async Task PlazoLegal_SegundaConfirmacionCancelada_NoFactura()
        {
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>.That.Contains("Se van a facturar"), A<bool>._)).Returns(true);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>.That.Contains("Se avisará a Administración"), A<bool>._)).Returns(false);
            PreviaDeDosEmpresas(empresa => new PreviaFinDeMesDTO
            {
                Grupos = empresa == "1" ? new List<GrupoPreviaFinDeMesDTO> { QueSupera(Grupo("1", "2341", "0", 121m, 930001, 1)) } : new()
            });
            var vm = await CargadoAsync();
            vm.Grupos[0].PlazoLegalAceptado = true;

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.Ocupado);
        }

        [TestMethod]
        public async Task PlazoLegal_SinElBloqueEnLaPrevia_NoSupera()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            Assert.IsTrue(vm.Grupos.All(g => !g.SuperaPlazoLegal && g.TextoPlazoLegal == null));
            Assert.IsNull(vm.TextoPlazoLegal);
        }

        // ---------- Juntar contactos ----------

        [TestMethod]
        public async Task JuntarContactos_GuardaLaPreferenciaYVuelveAPedirLaPrevia()
        {
            Confirma(true);
            bool junto = false;
            PreviaDeDosEmpresas(empresa =>
            {
                if (empresa != "1")
                {
                    return new PreviaFinDeMesDTO();
                }
                if (!junto)
                {
                    return new PreviaFinDeMesDTO { Grupos = new List<GrupoPreviaFinDeMesDTO> { Grupo("1", "2341", "0", 121m, 930001, 1), Grupo("1", "2341", "2", 242m, 930002, 2) } };
                }
                GrupoPreviaFinDeMesDTO unido = Grupo("1", "2341", "0", 363m, 930001, 1, 2);
                unido.Clave = "1|2341|*|G21";
                unido.JuntarContactos = true;
                unido.ContactosIncluidos = new List<string> { "0", "2" };
                return new PreviaFinDeMesDTO { Grupos = new List<GrupoPreviaFinDeMesDTO> { unido } };
            });
            A.CallTo(() => servicio.GuardarPreferenciaClienteFinDeMes("1", "2341", true))
                .Invokes(() => junto = true)
                .Returns(Task.FromResult(new PreferenciaClienteFinDeMesDTO { Empresa = "1", Cliente = "2341", JuntarContactos = true }));
            var vm = await CargadoAsync();
            Assert.AreEqual("Juntar todos sus contactos en una factura", vm.Grupos[0].TextoAccionContactos);

            await vm.CambiarModoContactosCommand.ExecuteAsync(vm.Grupos[0]);

            A.CallTo(() => servicio.GuardarPreferenciaClienteFinDeMes("1", "2341", true)).MustHaveHappenedOnceExactly();
            GrupoFinDeMesFila fila = vm.Grupos.Single();
            Assert.AreEqual("1|2341|*|G21", fila.Clave);
            Assert.IsTrue(fila.JuntarContactos);
            Assert.AreEqual("Todos sus contactos en una factura", fila.TextoModoContactos);
            Assert.IsTrue(fila.PuedeCambiarModoContactos, "se puede volver a una por contacto");
            Assert.AreEqual("0, 2", fila.TextoContactosIncluidos);
            Assert.IsTrue(fila.Marcado);
            Assert.AreEqual(4, previasPedidas.Count, "dos empresas al abrir y otras dos al cambiar");
        }

        [TestMethod]
        public async Task JuntarContactos_SinConfirmar_NoGuardaNada()
        {
            Confirma(false);
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            await vm.CambiarModoContactosCommand.ExecuteAsync(Fila(vm, "1", "2341", "0"));

            A.CallTo(() => servicio.GuardarPreferenciaClienteFinDeMes(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
            Assert.AreEqual(2, previasPedidas.Count);
        }

        [TestMethod]
        public async Task JuntarContactos_LaApiDiceQueNo_SeEnseniaYNoSeRecarga()
        {
            Confirma(true);
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.GuardarPreferenciaClienteFinDeMes(A<string>._, A<string>._, A<bool>._))
                .ThrowsAsync(new InvalidOperationException("Falta la tabla dbo.ClientesFinDeMes."));
            var vm = await CargadoAsync();

            await vm.CambiarModoContactosCommand.ExecuteAsync(Fila(vm, "1", "2341", "0"));

            Assert.AreEqual("Falta la tabla dbo.ClientesFinDeMes.", vm.MensajeError);
            A.CallTo(() => dialogos.ShowError("Falta la tabla dbo.ClientesFinDeMes.")).MustHaveHappenedOnceExactly();
            Assert.AreEqual(2, previasPedidas.Count);
            Assert.IsFalse(vm.Ocupado);
        }

        // ---------- Facturar y resultado ----------

        [TestMethod]
        public async Task Facturar_UnaLlamadaPorEmpresaConSusGrupos_YLosFacturadosSalenDeLaLista()
        {
            Confirma(true);
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._))
                .ReturnsLazily((FacturarFinDeMesRequestDTO r) =>
                {
                    facturasPedidas.Add(r);
                    var resultado = new ResultadoFacturacionFinDeMesDTO { Empresa = r.Empresa };
                    foreach (GrupoConfirmadoFinDeMesDTO g in r.GruposConfirmados.Where(g => g.Clave != "1|2341|2|G21"))
                    {
                        resultado.Facturas.Add(new FacturaFinDeMesDTO { Clave = g.Clave, Cliente = g.Clave.Split('|')[1], NumeroFactura = "NV26/" + g.Clave.Length });
                    }
                    if (r.Empresa == "1")
                    {
                        resultado.Errores.Add(new ErrorFinDeMesDTO { Clave = "1|2341|2|G21", Cliente = "2341", PedidoDestino = 930002, Mensaje = "Descuadre" });
                        resultado.Avisos.Add("Revise el pedido 930002.");
                    }
                    return Task.FromResult(resultado);
                });
            var vm = await CargadoAsync();
            vm.FechaCorte = new DateTime(2026, 11, 30);
            await vm.ActualizarCommand.ExecuteAsync(null);

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            CollectionAssert.AreEqual(new[] { "1", "3" }, facturasPedidas.Select(p => p.Empresa).ToArray());
            Assert.IsTrue(facturasPedidas.All(p => p.FechaCorte == "2026-11-30"));
            Assert.AreEqual(3, facturasPedidas[0].GruposConfirmados.Count);
            Assert.AreEqual("h23412", facturasPedidas[0].GruposConfirmados.Single(g => g.Clave == "1|2341|2|G21").Huella);
            CollectionAssert.AreEqual(new[] { "3|40183|0|G21" }, facturasPedidas[1].GruposConfirmados.Select(g => g.Clave).ToArray());
            Assert.AreEqual(3, vm.Facturas.Count);
            Assert.IsTrue(vm.Facturas.All(f => f.Empresa == "1" || f.Empresa == "3"), "la empresa de la llamada si la API no la pone");
            Assert.AreEqual("Descuadre", vm.Errores.Single().Mensaje);
            Assert.AreEqual("Empresa 1: Revise el pedido 930002.", vm.AvisosResultado.Single());
            Assert.AreEqual("1|2341|2|G21", vm.Grupos.Single().Clave, "solo queda el que no se ha facturado");
            Assert.AreEqual("3 facturas, 0 grupos saltados, 1 error", vm.Resumen);
            Assert.IsFalse(vm.HayGruposCambiados);
            Assert.IsFalse(vm.EstaProcesando);
            A.CallTo(() => dialogos.ShowNotification(FacturarFinDeMesDialogViewModel.TITULO, "3 facturas, 0 grupos saltados, 1 error")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Facturar_SinGruposMarcadosEnUnaEmpresa_NoLaLlama()
        {
            Confirma(true);
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();
            Fila(vm, "3", "40183", "0").Marcado = false;

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            Assert.AreEqual("1", facturasPedidas.Single().Empresa, "GruposConfirmados vacío daría 400");
            Assert.IsNull(vm.ConstruirPeticion("3"));
        }

        [TestMethod]
        public async Task Facturar_ConfirmacionCancelada_NoLlamaALaApi()
        {
            Confirma(false);
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowConfirmationAnswer(FacturarFinDeMesDialogViewModel.TITULO, A<string>.That.Contains("Se van a facturar 4 grupos"), true))
                .MustHaveHappenedOnceExactly();
            Assert.AreEqual(4, vm.Grupos.Count);
            Assert.IsFalse(vm.Ocupado);
        }

        [TestMethod]
        public async Task Facturar_HuellaCambiada_LoDiceYPideActualizar_YLosSinMarcarNoSalenComoSaltados()
        {
            Confirma(true);
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._))
                .ReturnsLazily((FacturarFinDeMesRequestDTO r) => Task.FromResult(r.Empresa == "1"
                    ? new ResultadoFacturacionFinDeMesDTO
                    {
                        Facturas = new List<FacturaFinDeMesDTO> { new() { Clave = "1|2341|0|G21", NumeroFactura = "NV26/1" } },
                        Saltados = new List<ClienteFinDeMesSaltadoDTO>
                        {
                            new() { Clave = "1|2341|2|G21", Cliente = "2341", Motivo = "Ha cambiado desde la vista previa: vuelva a revisarlo." },
                            new() { Clave = "1|15191|0|G21", Cliente = "15191", Motivo = "No estaba entre los grupos confirmados." }
                        }
                    }
                    : new ResultadoFacturacionFinDeMesDTO()));
            var vm = await CargadoAsync();
            Fila(vm, "1", "15191", "0").Marcado = false;

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            Assert.AreEqual("Ha cambiado desde la vista previa: vuelva a revisarlo.", vm.Saltados.Single().Motivo, "el motivo, tal cual");
            Assert.IsTrue(vm.HayGruposCambiados);
            Assert.IsTrue(vm.PreviaDesactualizada);
            Assert.IsFalse(vm.FacturarFinDeMesCommand.CanExecute(null), "hay que actualizar antes de volver a facturar");
            StringAssert.Contains(vm.Resumen, "Pulse «Actualizar»");
            Assert.AreEqual(3, vm.Grupos.Count);
        }

        [TestMethod]
        public async Task Facturar_SaltadoPorPlazoLegalSinAceptar_NoSeTomaPorHuellaCambiada()
        {
            Confirma(true);
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._))
                .ReturnsLazily((FacturarFinDeMesRequestDTO r) => Task.FromResult(r.Empresa == "3"
                    ? new ResultadoFacturacionFinDeMesDTO
                    {
                        Saltados = new List<ClienteFinDeMesSaltadoDTO>
                        {
                            new() { Clave = "3|40183|0|G21", Codigo = FacturarFinDeMesDialogViewModel.CODIGO_PLAZO_LEGAL_SIN_ACEPTAR, Motivo = "Supera los 60 días y no se ha aceptado." }
                        }
                    }
                    : new ResultadoFacturacionFinDeMesDTO()));
            var vm = await CargadoAsync();

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            Assert.AreEqual("Supera los 60 días y no se ha aceptado.", vm.Saltados.Single().Motivo);
            Assert.IsFalse(vm.HayGruposCambiados);
            Assert.IsFalse(vm.PreviaDesactualizada);
        }

        [TestMethod]
        public async Task Facturar_UnaEmpresaFalla_LaOtraSeFacturaYSeDiceElError()
        {
            Confirma(true);
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>.That.Matches(r => r.Empresa == "1")))
                .ThrowsAsync(new InvalidOperationException("No ha confirmado ningún grupo de la vista previa: no hay nada que facturar."));
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>.That.Matches(r => r.Empresa == "3")))
                .Returns(Task.FromResult(new ResultadoFacturacionFinDeMesDTO { Facturas = new List<FacturaFinDeMesDTO> { new() { Clave = "3|40183|0|G21", NumeroFactura = "GB26/1" } } }));
            var vm = await CargadoAsync();

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            StringAssert.Contains(vm.MensajeError, "Empresa 1: No ha confirmado ningún grupo");
            Assert.AreEqual("GB26/1", vm.Facturas.Single().NumeroFactura);
            Assert.AreEqual(3, vm.Grupos.Count);
            Assert.IsFalse(vm.Ocupado);
        }

        // ---------- Plazo legal: contrato real ----------

        [TestMethod]
        public async Task PlazoLegal_DetalleConLosVencimientosPrevistos_YDiasDesdeLaEntrega()
        {
            PreviaDeUnaEmpresa(QueSupera(Grupo("1", "2341", "0", 121m, 930001, 1)));
            var vm = await CargadoAsync();

            string detalle = vm.Grupos[0].TextoDetallePlazoLegal;

            Assert.AreEqual("Vencimientos previstos: 16/11/2026, 16/12/2026 · el último a 75 días de la entrega más antigua (albarán 732380 del 02/10/2026): supera en 15 días el máximo legal de 60.", detalle);
            Assert.IsFalse(vm.Grupos[0].PlazoLegalNoCalculable);
        }

        [TestMethod]
        public async Task PlazoLegal_NoCalculable_LoDiceSinBloquear()
        {
            GrupoPreviaFinDeMesDTO grupo = Grupo("1", "2341", "0", 121m, 930001, 1);
            grupo.PlazoLegal = new PlazoLegalFinDeMesDTO { Calculable = false, Supera = false };
            PreviaDeUnaEmpresa(grupo);
            var vm = await CargadoAsync();

            GrupoFinDeMesFila fila = vm.Grupos[0];
            Assert.IsTrue(fila.PlazoLegalNoCalculable);
            StringAssert.Contains(fila.TextoDetallePlazoLegal, "no se ha podido calcular");
            Assert.IsTrue(fila.Marcado && fila.SeFactura, "no bloquea");
            Assert.IsFalse(fila.SuperaPlazoLegal);
        }

        [TestMethod]
        public async Task Facturar_LaFacturaQueSuperaTraeSuTexto()
        {
            Confirma(true);
            PreviaDeUnaEmpresa(Grupo("1", "2341", "0", 121m, 930001, 1));
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._)).Returns(Task.FromResult(new ResultadoFacturacionFinDeMesDTO
            {
                Facturas = new List<FacturaFinDeMesDTO> { new() { Clave = "1|2341|0|G21", NumeroFactura = "NV26/1", PlazoLegal = new PlazoLegalFinDeMesDTO { Calculable = true, Supera = true, Texto = "78 días" } } }
            }));
            var vm = await CargadoAsync();

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            Assert.AreEqual("78 días", vm.Facturas.Single().TextoPlazoLegal);
        }

        // ---------- «Al completar el pedido» sin completar ----------

        [TestMethod]
        public async Task SinCompletar_SaleSinMarcar_ConSuSenial_YSuFiltro()
        {
            PreviaDeUnaEmpresa(SinCompletar(Grupo("1", "2341", "0", 121m, 930001, 1)), Grupo("1", "15191", "0", 60.5m, 930003, 2));
            var vm = await CargadoAsync();
            GrupoFinDeMesFila sinCompletar = Fila(vm, "1", "2341", "0");

            Assert.IsTrue(sinCompletar.SinCompletar);
            Assert.IsFalse(sinCompletar.Marcado, "decisión de Carlos: desmarcado");
            Assert.IsTrue(sinCompletar.PuedeMarcarse, "se puede marcar a mano");
            Assert.AreEqual("Pedido sin completar: quedan 3 líneas por servir en el pedido 930001.", sinCompletar.TextoSinCompletar);
            Assert.IsNull(sinCompletar.TextoPlazoLegal, "señal distinta de la del plazo legal");
            Assert.AreEqual(1, vm.GruposMarcados);
            StringAssert.Contains(vm.TextoSinCompletar, "1 grupo tiene pedidos «Al completar el pedido» sin completar");

            vm.SoloSinCompletar = true;
            Assert.AreEqual("2341", vm.GruposVisibles.Single().Cliente);

            sinCompletar.Marcado = true;
            Assert.IsTrue(sinCompletar.SeFactura);
            StringAssert.Contains(vm.TextoConfirmacion(), "1 grupo marcado tiene pedidos «Al completar el pedido» sin completar: se factura lo servido.");
        }

        [TestMethod]
        public async Task SinCompletar_TrasActualizar_SigueSinMarcar_SalvoQueUstedLoMarcaraAMano()
        {
            bool sinCompletar = false;
            PreviaDeDosEmpresas(empresa => empresa == "1"
                ? new PreviaFinDeMesDTO
                {
                    Grupos = new List<GrupoPreviaFinDeMesDTO>
                    {
                        sinCompletar ? SinCompletar(Grupo("1", "2341", "0", 121m, 930001, 1)) : Grupo("1", "2341", "0", 121m, 930001, 1),
                        SinCompletar(Grupo("1", "15191", "0", 60.5m, 930003, 2))
                    }
                }
                : new PreviaFinDeMesDTO());
            var vm = await CargadoAsync();
            Assert.IsTrue(Fila(vm, "1", "2341", "0").Marcado, "aún no tenía nada sin completar");
            Fila(vm, "1", "15191", "0").Marcado = true; // a mano
            sinCompletar = true;

            await vm.ActualizarCommand.ExecuteAsync(null);

            Assert.IsFalse(Fila(vm, "1", "2341", "0").Marcado, "lo marcado por defecto se recalcula: ahora tiene pedidos sin completar");
            Assert.IsTrue(Fila(vm, "1", "15191", "0").Marcado, "lo marcado a mano se respeta");
        }

        [TestMethod]
        public async Task MarcarLosVisibles_ConSinCompletarOPlazoLegal_PreguntaAntes_YConNoSoloMarcaLosDemas()
        {
            Confirma(false);
            PreviaDeUnaEmpresa(SinCompletar(Grupo("1", "2341", "0", 121m, 930001, 1)), QueSupera(Grupo("1", "2341", "2", 242m, 930002, 2)),
                Grupo("1", "15191", "0", 60.5m, 930003, 3));
            var vm = await CargadoAsync();
            vm.DesmarcarTodosCommand.Execute(null);

            vm.MarcarTodosCommand.Execute(null);

            A.CallTo(() => dialogos.ShowConfirmationAnswer(FacturarFinDeMesDialogViewModel.TITULO,
                A<string>.That.Contains("1 grupo tiene pedidos «Al completar el pedido» sin completar (se facturaría lo servido) y 1 grupo supera el plazo legal de 60 días"), true))
                .MustHaveHappenedOnceExactly();
            Assert.IsTrue(Fila(vm, "1", "15191", "0").Marcado);
            Assert.IsFalse(Fila(vm, "1", "2341", "0").Marcado);
            Assert.IsFalse(Fila(vm, "1", "2341", "2").Marcado);
            Assert.IsFalse(Fila(vm, "1", "2341", "2").PlazoLegalAceptado);
        }

        [TestMethod]
        public async Task MarcarLosVisibles_ConSi_LosMarcaTambien_AceptandoElPlazoLegal()
        {
            Confirma(true);
            PreviaDeUnaEmpresa(SinCompletar(Grupo("1", "2341", "0", 121m, 930001, 1)), QueSupera(Grupo("1", "2341", "2", 242m, 930002, 2)));
            var vm = await CargadoAsync();

            vm.MarcarTodosCommand.Execute(null);

            Assert.IsTrue(vm.Grupos.All(g => g.SeFactura));
            Assert.IsTrue(Fila(vm, "1", "2341", "2").PlazoLegalAceptado);
            CollectionAssert.AreEqual(new[] { "1|2341|2|G21" }, vm.ConstruirPeticion("1").PlazoLegalAceptado);
        }

        [TestMethod]
        public async Task MarcarLosVisibles_SinNadaDelicado_NoPregunta()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();
            vm.DesmarcarTodosCommand.Execute(null);

            vm.MarcarTodosCommand.Execute(null);

            Assert.AreEqual(4, vm.GruposMarcados);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        // ---------- Fecha de cada albarán ----------

        [TestMethod]
        public async Task Fechas_CadaAlbaranConSuFecha_YEnLaFilaLaMasAntigua()
        {
            GrupoPreviaFinDeMesDTO grupo = Grupo("1", "2341", "0", 121m, 930001, 700001, 700002, 700003);
            grupo.Pedidos[0].AlbaranesDetalle = new List<AlbaranPreviaFinDeMesDTO>
            {
                new() { Numero = 700002, Fecha = new DateTime(2026, 11, 20) },
                new() { Numero = 700001, Fecha = new DateTime(2026, 11, 3) }
            };
            PreviaDeUnaEmpresa(grupo);
            var vm = await CargadoAsync();

            GrupoFinDeMesFila fila = vm.Grupos[0];
            Assert.AreEqual(new DateTime(2026, 11, 3), fila.FechaAlbaranMasAntiguo);
            Assert.AreEqual("700001 (03/11/2026), 700002 (20/11/2026), 700003", fila.Pedidos[0].TextoAlbaranes, "el que no trae fecha, sin ella");
        }

        [TestMethod]
        public async Task Fechas_SinElDetalle_SoloLosNumeros()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            Assert.IsNull(Fila(vm, "1", "2341", "0").FechaAlbaranMasAntiguo);
            Assert.AreEqual("700001, 700002", Fila(vm, "1", "2341", "0").Pedidos[0].TextoAlbaranes);
        }

        // ---------- Cambiar forma y plazos de pago ----------

        private readonly List<CambiarPlazosGrupoFinDeMesRequestDTO> plazosPedidos = new();

        /// <summary>La API: el ensayo y el aplicar devuelven el grupo con los plazos nuevos, sin superar y con huella nueva.</summary>
        private void PlazosResponden()
        {
            A.CallTo(() => servicio.CambiarPlazosGrupoFinDeMes(A<CambiarPlazosGrupoFinDeMesRequestDTO>._))
                .ReturnsLazily((CambiarPlazosGrupoFinDeMesRequestDTO r) =>
                {
                    plazosPedidos.Add(r);
                    GrupoPreviaFinDeMesDTO recalculado = Grupo("1", "2341", "0", 121m, 930001, 1);
                    recalculado.Huella = "nueva";
                    recalculado.PlazosPago = r.PlazosPago;
                    recalculado.PlazoLegal = new PlazoLegalFinDeMesDTO
                    {
                        Calculable = true, Supera = false, DiasMaximos = 60, Dias = 45, FechaEntregaMasAntigua = new DateTime(2026, 10, 2),
                        Vencimientos = new List<DateTime> { new(2026, 11, 16) }
                    };
                    return Task.FromResult(new CambioPlazosGrupoFinDeMesDTO
                    {
                        Ensayo = r.Ensayo,
                        Grupo = recalculado,
                        Pedidos = new List<CambioPlazosPedidoFinDeMesDTO>
                        {
                            new() { Pedido = 930001, FormaPagoAnterior = "RCB", PlazosPagoAnterior = "2/30/60", FormaPago = "RCB", PlazosPago = r.PlazosPago, PrimerVencimiento = new DateTime(2026, 11, 16) }
                        },
                        Avisos = new List<string> { "El pedido 930001 tiene «Fijar primer vencimiento»: no se ha tocado." }
                    });
                });
        }

        [TestMethod]
        public async Task CambiarPlazos_AlElegir_EnsayaYEnseniaComoQuedaria()
        {
            PreviaDeUnaEmpresa(QueSupera(Grupo("1", "2341", "0", 121m, 930001, 1)));
            PlazosResponden();
            var vm = Crear();
            vm.FechaCorte = new DateTime(2026, 11, 30);
            await vm.ActualizarCommand.ExecuteAsync(null);
            GrupoFinDeMesFila fila = vm.Grupos[0];

            vm.CambiarPlazosCommand.Execute(fila);
            Assert.IsTrue(vm.HayEdicionPlazos);
            Assert.AreEqual("1/30", vm.EdicionPlazos.PlazosPago);
            Assert.IsFalse(vm.AplicarPlazosCommand.CanExecute(null), "sin cambio no hay nada que aplicar");

            vm.EdicionPlazos.PlazosPago = "CONTADO";
            await vm.UltimoEnsayo;

            CambiarPlazosGrupoFinDeMesRequestDTO ensayo = plazosPedidos.Single();
            Assert.IsTrue(ensayo.Ensayo);
            Assert.AreEqual("1", ensayo.Empresa);
            Assert.AreEqual("2026-11-30", ensayo.FechaCorte, "la de la previa");
            Assert.AreEqual("1|2341|0|G21", ensayo.Clave);
            Assert.AreEqual("h23410", ensayo.Huella);
            Assert.IsNull(ensayo.FormaPago, "la forma no ha cambiado: no se manda");
            Assert.AreEqual("CONTADO", ensayo.PlazosPago);
            StringAssert.Contains(vm.EdicionPlazos.TextoResultado, "Vencimientos previstos: 16/11/2026");
            StringAssert.Contains(vm.EdicionPlazos.TextoResultado, "el último a 45 días de la entrega más antigua");
            StringAssert.Contains(vm.EdicionPlazos.TextoResultado, "Deja de superar los 60 días desde la entrega.");
            StringAssert.Contains(vm.EdicionPlazos.TextoResultado, "Pedido 930001: RCB 2/30/60 → RCB CONTADO (1.er vto. 16/11/2026)");
            StringAssert.Contains(vm.EdicionPlazos.TextoResultado, "Fijar primer vencimiento");
            Assert.IsTrue(vm.AplicarPlazosCommand.CanExecute(null));
            Assert.AreSame(fila, vm.Grupos[0], "el ensayo no toca la lista");
            Assert.AreEqual("h23410", vm.Grupos[0].Huella);

            vm.EdicionPlazos.FormaPago = "EFC";
            await vm.UltimoEnsayo;
            Assert.AreEqual("EFC", plazosPedidos.Last().FormaPago, "la forma cambiada sí se manda");
        }

        [TestMethod]
        public async Task CambiarPlazos_Aplicar_SustituyeElGrupoConSuHuellaNueva_YConservaLoMarcado()
        {
            Confirma(true);
            PreviaDeUnaEmpresa(QueSupera(Grupo("1", "2341", "0", 121m, 930001, 1)), Grupo("1", "15191", "0", 60.5m, 930003, 2));
            PlazosResponden();
            var vm = await CargadoAsync();
            Fila(vm, "1", "15191", "0").Marcado = false; // a mano, en otro grupo
            GrupoFinDeMesFila antes = Fila(vm, "1", "2341", "0");
            Assert.IsFalse(antes.Marcado, "superaba los 60 días");

            vm.CambiarPlazosCommand.Execute(antes);
            vm.EdicionPlazos.PlazosPago = "CONTADO";
            await vm.UltimoEnsayo;
            await vm.AplicarPlazosCommand.ExecuteAsync(null);

            Assert.IsFalse(plazosPedidos.Last().Ensayo);
            GrupoFinDeMesFila despues = Fila(vm, "1", "2341", "0");
            Assert.AreNotSame(antes, despues);
            Assert.AreEqual("nueva", despues.Huella);
            Assert.AreEqual("CONTADO", despues.Grupo.PlazosPago);
            Assert.IsFalse(despues.SuperaPlazoLegal);
            Assert.IsTrue(despues.Marcado, "ya no supera y no lo había tocado: marcado por defecto");
            Assert.IsFalse(Fila(vm, "1", "15191", "0").Marcado, "lo marcado a mano se conserva");
            Assert.AreEqual(2, vm.Grupos.Count);
            Assert.IsFalse(vm.HayEdicionPlazos);
            Assert.AreSame(despues, vm.GrupoSeleccionado);
            Assert.AreEqual("nueva", vm.ConstruirPeticion("1").GruposConfirmados.Single().Huella, "se factura con la huella nueva");
            A.CallTo(() => dialogos.ShowNotification(FacturarFinDeMesDialogViewModel.TITULO, A<string>.That.Contains("Fijar primer vencimiento"))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(2, previasPedidas.Count, "no hace falta volver a pedir la previa");
            Assert.IsFalse(vm.Ocupado);
        }

        [TestMethod]
        public async Task CambiarPlazos_Aplicar_ConservaElDesmarcadoAMano()
        {
            PreviaDeUnaEmpresa(Grupo("1", "2341", "0", 121m, 930001, 1));
            PlazosResponden();
            var vm = await CargadoAsync();
            vm.Grupos[0].Marcado = false;

            vm.CambiarPlazosCommand.Execute(vm.Grupos[0]);
            vm.EdicionPlazos.PlazosPago = "CONTADO";
            await vm.UltimoEnsayo;
            await vm.AplicarPlazosCommand.ExecuteAsync(null);

            Assert.AreEqual("nueva", vm.Grupos[0].Huella);
            Assert.IsFalse(vm.Grupos[0].Marcado);
        }

        [TestMethod]
        public async Task CambiarPlazos_400_SeEnseniaTalCual_YNoSeDejaAplicar()
        {
            PreviaDeUnaEmpresa(Grupo("1", "2341", "0", 121m, 930001, 1));
            A.CallTo(() => servicio.CambiarPlazosGrupoFinDeMes(A<CambiarPlazosGrupoFinDeMesRequestDTO>._))
                .ThrowsAsync(new ErrorApiFinDeMesException(HttpStatusCode.BadRequest, "La forma de pago RCB exige CCC y el pedido 930001 no lo tiene (ni en la ficha de su contacto)."));
            var vm = await CargadoAsync();

            vm.CambiarPlazosCommand.Execute(vm.Grupos[0]);
            vm.EdicionPlazos.PlazosPago = "3/30/60/90";
            await vm.UltimoEnsayo;

            Assert.AreEqual("La forma de pago RCB exige CCC y el pedido 930001 no lo tiene (ni en la ficha de su contacto).", vm.EdicionPlazos.MensajeError);
            Assert.IsFalse(vm.EdicionPlazos.GrupoCambiado);
            Assert.IsFalse(vm.PreviaDesactualizada);
            Assert.IsFalse(vm.AplicarPlazosCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task CambiarPlazos_409AlAplicar_DiceQueHaCambiado_OfreceActualizar_YNoTocaLaLista()
        {
            PreviaDeUnaEmpresa(Grupo("1", "2341", "0", 121m, 930001, 1));
            PlazosResponden();
            A.CallTo(() => servicio.CambiarPlazosGrupoFinDeMes(A<CambiarPlazosGrupoFinDeMesRequestDTO>.That.Matches(r => !r.Ensayo)))
                .ThrowsAsync(new ErrorApiFinDeMesException(HttpStatusCode.Conflict, "El grupo ha cambiado desde la vista previa: actualice la vista previa y vuelva a intentarlo."));
            var vm = await CargadoAsync();
            GrupoFinDeMesFila fila = vm.Grupos[0];

            vm.CambiarPlazosCommand.Execute(fila);
            vm.EdicionPlazos.PlazosPago = "CONTADO";
            await vm.UltimoEnsayo;
            await vm.AplicarPlazosCommand.ExecuteAsync(null);

            Assert.AreEqual("El grupo ha cambiado desde la vista previa: actualice la vista previa y vuelva a intentarlo.", vm.EdicionPlazos.MensajeError);
            Assert.IsTrue(vm.EdicionPlazos.GrupoCambiado);
            Assert.IsTrue(vm.PreviaDesactualizada);
            Assert.IsFalse(vm.FacturarFinDeMesCommand.CanExecute(null));
            Assert.IsFalse(vm.AplicarPlazosCommand.CanExecute(null));
            Assert.IsTrue(vm.ActualizarCommand.CanExecute(null), "se ofrece «Actualizar»");
            Assert.AreSame(fila, vm.Grupos[0]);

            await vm.ActualizarCommand.ExecuteAsync(null);
            Assert.IsFalse(vm.HayEdicionPlazos, "al actualizar se cierra el panel");
            Assert.IsFalse(vm.PreviaDesactualizada);
        }

        [TestMethod]
        public async Task CambiarPlazos_DobleClicEnAplicar_SoloUnaVez()
        {
            PreviaDeUnaEmpresa(Grupo("1", "2341", "0", 121m, 930001, 1));
            PlazosResponden();
            var vm = await CargadoAsync();
            vm.CambiarPlazosCommand.Execute(vm.Grupos[0]);
            vm.EdicionPlazos.PlazosPago = "CONTADO";
            await vm.UltimoEnsayo;
            var pendiente = new TaskCompletionSource<CambioPlazosGrupoFinDeMesDTO>();
            A.CallTo(() => servicio.CambiarPlazosGrupoFinDeMes(A<CambiarPlazosGrupoFinDeMesRequestDTO>.That.Matches(r => !r.Ensayo)))
                .Invokes((CambiarPlazosGrupoFinDeMesRequestDTO r) => plazosPedidos.Add(r))
                .Returns(pendiente.Task);

            Task primera = vm.AplicarPlazosCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.Ocupado);
            Assert.IsFalse(vm.AplicarPlazosCommand.CanExecute(null));
            await vm.AplicarPlazosAsync(); // el segundo clic
            pendiente.SetResult(new CambioPlazosGrupoFinDeMesDTO { Grupo = Grupo("1", "2341", "0", 121m, 930001, 1) });
            await primera;

            Assert.AreEqual(1, plazosPedidos.Count(p => !p.Ensayo));
            Assert.IsFalse(vm.Ocupado);
        }

        // ---------- Retener y levantar ----------

        [TestMethod]
        public async Task Retener_PideElMotivo_LoGuarda_YVuelveAPedirLaPrevia()
        {
            bool retenido = false;
            PreviaDeDosEmpresas(empresa => empresa != "1"
                ? new PreviaFinDeMesDTO()
                : retenido
                    ? new PreviaFinDeMesDTO
                    {
                        Saltados = new List<ClienteFinDeMesSaltadoDTO> { new() { Cliente = "2341", Clave = "1|2341|0|G21", Codigo = "RETENIDO", Motivo = "Retenido por Alfredo hasta el 15/12: espera" } },
                        Retenidos = new List<RetenidoFinDeMesDTO> { new() { Cliente = "2341", Nombre = "Cliente 2341", Mes = new DateTime(2026, 11, 1), Motivo = "espera", Usuario = "Alfredo", FechaTope = new DateTime(2026, 12, 15), Base = 100m } }
                    }
                    : new PreviaFinDeMesDTO { Grupos = new List<GrupoPreviaFinDeMesDTO> { Grupo("1", "2341", "0", 121m, 930001, 1) } });
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns("  espera al siguiente pedido ");
            A.CallTo(() => servicio.RetenerClienteFinDeMes("1", "2341", "espera al siguiente pedido", null))
                .Invokes(() => retenido = true)
                .Returns(Task.FromResult(new RetenidoFinDeMesDTO()));
            var vm = await CargadoAsync();

            await vm.RetenerClienteCommand.ExecuteAsync(vm.Grupos[0]);

            A.CallTo(() => servicio.RetenerClienteFinDeMes("1", "2341", "espera al siguiente pedido", null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.GetText(FacturarFinDeMesDialogViewModel.TITULO, A<string>.That.Contains("día 15 del mes siguiente"))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, vm.Grupos.Count);
            RetenidoFinDeMesDTO fila = vm.Retenidos.Single();
            Assert.AreEqual("1", fila.Empresa, "la empresa de la petición si la API no la pone");
            Assert.AreEqual("noviembre de 2026", fila.TextoMes);
            Assert.IsTrue(vm.HayRetenidos);
            Assert.AreEqual(0, vm.SaltadosPrevia.Count, "el retenido va en su pestaña, no en «No entran»");
            Assert.AreEqual(FacturarFinDeMesDialogViewModel.PESTANA_RETENIDOS, vm.PestanaSeleccionada);
            Assert.AreEqual(4, previasPedidas.Count);
            Assert.IsFalse(vm.Ocupado);
        }

        [DataTestMethod]
        [DataRow(null, false)]
        [DataRow("   ", true)]
        public async Task Retener_SinMotivo_NoLlamaALaApi(string motivo, bool avisa)
        {
            PreviaDeDosEmpresas();
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns(motivo);
            var vm = await CargadoAsync();

            await vm.RetenerClienteCommand.ExecuteAsync(vm.Grupos[0]);

            A.CallTo(() => servicio.RetenerClienteFinDeMes(A<string>._, A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
            if (avisa)
            {
                A.CallTo(() => dialogos.ShowError("Para retener un cliente hay que escribir el motivo.")).MustHaveHappenedOnceExactly();
            }
            else
            {
                A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            }
            Assert.AreEqual(2, previasPedidas.Count);
            Assert.IsFalse(vm.Ocupado);
        }

        [TestMethod]
        public async Task Retener_LaApiDiceQueNo_SeEnseniaTalCual()
        {
            PreviaDeDosEmpresas();
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns("espera");
            A.CallTo(() => servicio.RetenerClienteFinDeMes(A<string>._, A<string>._, A<string>._, A<string>._))
                .ThrowsAsync(new ErrorApiFinDeMesException(HttpStatusCode.BadRequest, "El tope para retener los albaranes de octubre de 2026 era el 15/11/2026."));
            var vm = await CargadoAsync();

            await vm.RetenerClienteCommand.ExecuteAsync(vm.Grupos[0]);

            Assert.AreEqual("El tope para retener los albaranes de octubre de 2026 era el 15/11/2026.", vm.MensajeError);
            A.CallTo(() => dialogos.ShowError("El tope para retener los albaranes de octubre de 2026 era el 15/11/2026.")).MustHaveHappenedOnceExactly();
            Assert.AreEqual(2, previasPedidas.Count);
        }

        [TestMethod]
        public async Task Levantar_ConConfirmacion_BorraConSuMes_YVuelveAPedirLaPrevia()
        {
            Confirma(true);
            var retenido = new RetenidoFinDeMesDTO { Empresa = "3", Cliente = "40183", Nombre = "Centro", Mes = new DateTime(2026, 11, 1), Motivo = "espera", Usuario = "manuel", FechaTope = new DateTime(2026, 12, 15) };
            PreviaDeDosEmpresas(empresa => empresa == "3" ? new PreviaFinDeMesDTO { Retenidos = new List<RetenidoFinDeMesDTO> { retenido } } : new PreviaFinDeMesDTO());
            var vm = await CargadoAsync();

            await vm.LevantarRetencionCommand.ExecuteAsync(vm.Retenidos.Single());

            A.CallTo(() => dialogos.ShowConfirmationAnswer(FacturarFinDeMesDialogViewModel.TITULO, A<string>.That.Contains("La puso manuel con el motivo «espera». Sus albaranes de noviembre de 2026 entrarán en el fin de mes."))).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.LevantarRetencionFinDeMes("3", "40183", new DateTime(2026, 11, 1))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(4, previasPedidas.Count);
        }

        [TestMethod]
        public async Task Levantar_SinConfirmar_NoBorra()
        {
            Confirma(false);
            PreviaDeDosEmpresas(empresa => new PreviaFinDeMesDTO { Retenidos = empresa == "1" ? new List<RetenidoFinDeMesDTO> { new() { Cliente = "1", Mes = new DateTime(2026, 11, 1) } } : new() });
            var vm = await CargadoAsync();

            await vm.LevantarRetencionCommand.ExecuteAsync(vm.Retenidos.Single());

            A.CallTo(() => servicio.LevantarRetencionFinDeMes(A<string>._, A<string>._, A<DateTime>._)).MustNotHaveHappened();
            Assert.AreEqual(2, previasPedidas.Count);
        }

        [TestMethod]
        public async Task Facturar_SaltadoPorRetenido_NoSeTomaPorHuellaCambiada()
        {
            Confirma(true);
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._))
                .ReturnsLazily((FacturarFinDeMesRequestDTO r) => Task.FromResult(r.Empresa == "3"
                    ? new ResultadoFacturacionFinDeMesDTO
                    {
                        Saltados = new List<ClienteFinDeMesSaltadoDTO>
                        {
                            new() { Clave = "3|40183|0|G21", Codigo = FacturarFinDeMesDialogViewModel.CODIGO_RETENIDO, Motivo = "Retenido por manuel hasta el 15/12: espera" }
                        }
                    }
                    : new ResultadoFacturacionFinDeMesDTO()));
            var vm = await CargadoAsync();

            await vm.FacturarFinDeMesCommand.ExecuteAsync(null);

            Assert.AreEqual("Retenido por manuel hasta el 15/12: espera", vm.Saltados.Single().Motivo);
            Assert.IsFalse(vm.HayGruposCambiados);
            Assert.IsFalse(vm.PreviaDesactualizada);
        }

        [TestMethod]
        public void Ayudas_RetenerYExcluir_ExplicanLaDiferencia()
        {
            var vm = Crear();

            StringAssert.Contains(vm.TextoAyudaRetener, "Recomendado");
            StringAssert.Contains(vm.TextoAyudaRetener, "día 15 del mes siguiente");
            StringAssert.Contains(vm.TextoAyudaExcluir, "Solo en esta pasada");
        }

        // ---------- Albaranes del mes anterior sin facturar ----------

        private static InformeAlbaranesSinFacturarDTO InformePendiente() => new()
        {
            Mes = new DateTime(2026, 11, 1),
            FechaTope = new DateTime(2026, 12, 15),
            DiasHastaTope = 14,
            Texto = "Quedan 3 albaranes de noviembre sin facturar (tope: 15/12/2026).",
            Retenidos = new List<ClienteAlbaranesSinFacturarDTO>
            {
                new() { Empresa = "1", Cliente = "40183", Nombre = "Centro", Motivo = "espera", Usuario = "manuel", Retenido = true, Albaranes = new List<AlbaranSinFacturarDTO> { new() { Numero = 1, Fecha = new DateTime(2026, 11, 10), Pedido = 930050, Base = 10m } } }
            },
            NoRetenidos = new List<ClienteAlbaranesSinFacturarDTO>
            {
                new() { Empresa = "3", Cliente = "5", Nombre = "Otro", Albaranes = new List<AlbaranSinFacturarDTO> { new() { Numero = 2, Pedido = 930060, Base = 20m } } }
            },
            AlbaranesBaseCero = new List<AlbaranSinFacturarDTO> { new() { Empresa = "1", Cliente = "6", Numero = 3, Pedido = 930070, Base = 0m, BaseCero = true } },
            Albaranes = 3,
            Base = 30m
        };

        [TestMethod]
        public async Task AlbaranesPendientes_AvisoArribaConElTexto_YDetalleDeSoloLectura()
        {
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.AlbaranesMesAnteriorSinFacturar(null, null)).Returns(Task.FromResult(InformePendiente()));
            var vm = await CargadoAsync();

            Assert.IsTrue(vm.HayAlbaranesPendientes);
            Assert.AreEqual("Quedan 3 albaranes de noviembre sin facturar (tope: 15/12/2026).", vm.TextoAlbaranesPendientes);
            CollectionAssert.AreEqual(new[] { "Retenido", "Sin retener", "A 0 €" }, vm.AlbaranesPendientes.Select(a => a.Tipo).ToArray());
            AlbaranPendienteFinDeMesFila retenido = vm.AlbaranesPendientes[0];
            Assert.AreEqual("espera", retenido.Motivo);
            Assert.AreEqual("manuel", retenido.Usuario);
            Assert.AreEqual(new DateTime(2026, 11, 10), retenido.Fecha);
            Assert.AreEqual("3", vm.AlbaranesPendientes[1].Empresa);

            vm.VerAlbaranesPendientesCommand.Execute(null);
            Assert.AreEqual(FacturarFinDeMesDialogViewModel.PESTANA_ALBARANES_PENDIENTES, vm.PestanaSeleccionada);
            vm.AbrirPedidoCommand.Execute(vm.AlbaranesPendientes[1]);
            A.CallTo(() => abridor.Abrir("3", 930060)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task AlbaranesPendientes_SiLaLlamadaFalla_LaPantallaSigueSinElAviso()
        {
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.AlbaranesMesAnteriorSinFacturar(A<string>._, A<string>._)).ThrowsAsync(new ErrorApiFinDeMesException(HttpStatusCode.InternalServerError, "Error"));
            var vm = await CargadoAsync();

            Assert.IsFalse(vm.HayAlbaranesPendientes);
            Assert.IsNull(vm.TextoAlbaranesPendientes);
            Assert.AreEqual(0, vm.AlbaranesPendientes.Count);
            Assert.AreEqual(4, vm.Grupos.Count);
            Assert.IsNull(vm.MensajeError);
        }

        [TestMethod]
        public async Task AlbaranesPendientes_SinNadaPendiente_NoHayAviso()
        {
            PreviaDeDosEmpresas();
            A.CallTo(() => servicio.AlbaranesMesAnteriorSinFacturar(A<string>._, A<string>._)).Returns(Task.FromResult(new InformeAlbaranesSinFacturarDTO { Texto = "Nada", Albaranes = 0 }));
            var vm = await CargadoAsync();

            Assert.IsFalse(vm.HayAlbaranesPendientes);
        }

        // ---------- Doble ejecución ----------

        [TestMethod]
        public async Task DobleClicEnFacturar_SoloFacturaUnaVez()
        {
            Confirma(true);
            PreviaDeDosEmpresas();
            var pendiente = new TaskCompletionSource<ResultadoFacturacionFinDeMesDTO>();
            A.CallTo(() => servicio.FacturarFinDeMes(A<FacturarFinDeMesRequestDTO>._))
                .Invokes((FacturarFinDeMesRequestDTO r) => facturasPedidas.Add(r))
                .Returns(pendiente.Task);
            var vm = await CargadoAsync();

            Task primera = vm.FacturarFinDeMesCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.Ocupado);
            Assert.IsTrue(vm.EstaProcesando);
            Assert.IsFalse(vm.FacturarFinDeMesCommand.CanExecute(null));
            Assert.IsFalse(vm.ActualizarCommand.CanExecute(null));
            Assert.IsFalse(((IDialogoNesto)vm).CanCloseDialog());
            await vm.FacturarFinDeMesCommand.ExecuteAsync(null); // el segundo clic
            await vm.ActualizarAsync();
            pendiente.SetResult(new ResultadoFacturacionFinDeMesDTO());
            await primera;

            Assert.AreEqual(2, facturasPedidas.Count, "una llamada por empresa, de la primera pulsación");
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>.That.Contains("Se van a facturar"), A<bool>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(2, previasPedidas.Count, "Actualizar tampoco se lanza mientras se factura");
            Assert.IsFalse(vm.Ocupado);
        }

        // ---------- Abrir pedido ----------

        [TestMethod]
        public async Task AbrirPedido_AbreElPedidoConSuEmpresa()
        {
            PreviaDeDosEmpresas();
            var vm = await CargadoAsync();

            vm.AbrirPedidoCommand.Execute(Fila(vm, "3", "40183", "0").Pedidos[0]);
            vm.AbrirPedidoCommand.Execute(vm.SaltadosPrevia[0]);
            vm.AbrirPedidoCommand.Execute(new FacturaFinDeMesDTO { Empresa = "1", PedidoDestino = 0 });

            A.CallTo(() => abridor.Abrir("3", 930010)).MustHaveHappenedOnceExactly();
            A.CallTo(() => abridor.Abrir("1", 929999)).MustHaveHappenedOnceExactly();
            A.CallTo(() => abridor.Abrir(A<string>._, 0)).MustNotHaveHappened();
        }

        // ---------- La vista ----------

        [TestMethod]
        public void Vista_SeCargaConGrupos_NoBloqueaYTieneSuTamanio()
        {
            PreviaDeDosEmpresas(empresa => new PreviaFinDeMesDTO
            {
                Grupos = empresa == "1" ? new List<GrupoPreviaFinDeMesDTO> { QueSupera(Grupo("1", "2341", "0", 121m, 930001, 1)), Grupo("1", "2341", "2", 242m, 930002, 2) } : new()
            });
            Exception excepcion = null;
            var hilo = new System.Threading.Thread(() =>
            {
                try
                {
                    var vm = Crear();
                    vm.ActualizarAsync().GetAwaiter().GetResult();
                    vm.GrupoSeleccionado = vm.Grupos[0];
                    var vista = new FacturarFinDeMesDialog { DataContext = vm };
                    vista.Measure(new System.Windows.Size(1250, 800));
                    vista.Arrange(new System.Windows.Rect(0, 0, 1250, 800));
                    vista.UpdateLayout();

                    Assert.IsTrue(DialogoNesto.GetSinBloquear(vista), "no bloquea Nesto: se puede abrir el pedido y volver");
                    Assert.IsNotNull(DialogoNesto.GetEstiloVentana(vista));
                    Assert.AreEqual(System.Windows.Media.Colors.White, ((System.Windows.Media.SolidColorBrush)vista.Background).Color);
                }
                catch (Exception ex)
                {
                    excepcion = ex;
                }
            });
            hilo.SetApartmentState(System.Threading.ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (excepcion != null)
            {
                throw new AssertFailedException(excepcion.ToString(), excepcion);
            }
        }

        // ---------- Permisos y servicio ----------

        [TestMethod]
        public void Abre_ConLaFechaDeCorteDeHoy_YSinFacturarNada()
        {
            var vm = Crear();

            Assert.AreEqual(DateTime.Today, vm.FechaCorte);
            Assert.AreEqual(new DateTime(2026, 10, 30), FacturarFinDeMesDialogViewModel.FechaCortePorDefecto(new DateTime(2026, 10, 30, 13, 45, 0)));
            Assert.AreEqual("Facturar fin de mes", vm.Title);
            Assert.IsFalse(vm.FacturarFinDeMesCommand.CanExecute(null), "sin previa no se puede facturar");
            CollectionAssert.AreEqual(new[] { "1", "3" }, FacturarFinDeMesDialogViewModel.EmpresasFinDeMes.ToArray());
        }

        [TestMethod]
        public void MensajeError_400ConMessage_DevuelveElTexto_Y403Vacio_DiceQuienPuede()
        {
            Assert.AreEqual("La fecha de corte (01/12/2026) no puede ser posterior a hoy.",
                ServicioFacturacionRutas.MensajeErrorFinDeMes(HttpStatusCode.BadRequest, "{\"Message\":\"La fecha de corte (01/12/2026) no puede ser posterior a hoy.\"}"));
            StringAssert.Contains(ServicioFacturacionRutas.MensajeErrorFinDeMes(HttpStatusCode.Forbidden, ""), "Administración, Facturación, Dirección e Informática");
        }

        [TestMethod]
        public async Task SinPermiso_NiPreviaNiFacturar()
        {
            A.CallTo(() => configuracion.UsuarioEnGrupo(A<string>._)).Returns(false);
            var vm = Crear();

            Assert.IsFalse(vm.PuedeFacturarFinDeMes);
            Assert.IsFalse(vm.ActualizarCommand.CanExecute(null));
            Assert.IsFalse(vm.FacturarFinDeMesCommand.CanExecute(null));
            vm.OnDialogOpened(new ParametrosDialogo());
            await Task.Yield();
            A.CallTo(() => servicio.PreviaFinDeMes(A<FacturarFinDeMesRequestDTO>._)).MustNotHaveHappened();
        }

        [DataTestMethod]
        [DataRow(Constantes.GruposSeguridad.ADMINISTRACION)]
        [DataRow(Constantes.GruposSeguridad.FACTURACION)] // Carlos 30/10/26: Alfredo (Facturación) lanza el fin de mes
        [DataRow(Constantes.GruposSeguridad.DIRECCION)]
        [DataRow(Constantes.GruposSeguridad.INFORMATICA)]
        public void ConPermiso_PuedePedirLaPrevia(string grupo)
        {
            var conf = A.Fake<IConfiguracion>();
            A.CallTo(() => conf.UsuarioEnGrupo(grupo)).Returns(true);

            var vm = new FacturarFinDeMesDialogViewModel(conf, dialogos, servicio, abridor);

            Assert.IsTrue(vm.PuedeFacturarFinDeMes);
            Assert.IsTrue(vm.ActualizarCommand.CanExecute(null));
        }

        [TestMethod]
        public void Almacen_NoPuedeFacturarElFinDeMes()
        {
            var conf = A.Fake<IConfiguracion>();
            A.CallTo(() => conf.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)).Returns(true);

            Assert.IsFalse(FacturarFinDeMesDialogViewModel.TienePermiso(conf));
        }

        [TestMethod]
        public void Cerrar_DevuelveCancel()
        {
            var vm = Crear();
            IDialogoNesto dialogo = vm;
            ResultadoDialogo resultado = null;
            dialogo.RequestClose += r => resultado = r;

            vm.CerrarCommand.Execute(null);

            Assert.IsTrue(dialogo.CanCloseDialog());
            Assert.AreEqual(ResultadoBoton.Cancel, resultado.Result);
        }
    }
}
