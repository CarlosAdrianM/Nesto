using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cliente;
using Nesto.Modulos.Cliente.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ClienteTests
{
    /// <summary>
    /// Carlos 02/12/26 (NestoAPI, «Pasar el curso a cupón con IVA»): el botón solo sale si la API lo permite; primero el ensayo y su
    /// diálogo («Cancelar» por defecto); solo con «Hacer las dos facturas» se llama de verdad; los errores de la API, tal cual. La API es
    /// un doble (IEventosService).
    /// </summary>
    [TestClass]
    public class EventosCursoACuponTests
    {
        private readonly IEventosService eventos = A.Fake<IEventosService>();
        private readonly IConfiguracion configuracion = A.Fake<IConfiguracion>();
        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
        private readonly List<string> errores = new();
        private readonly List<string> notificaciones = new();

        public EventosCursoACuponTests()
        {
            A.CallTo(() => dialogos.ShowError(A<string>.Ignored)).Invokes((string m) => errores.Add(m));
            A.CallTo(() => dialogos.ShowNotification(A<string>.Ignored, A<string>.Ignored)).Invokes((string t, string m) => notificaciones.Add(m));
            A.CallTo(() => configuracion.UsuarioEnGrupo(A<string>.Ignored)).Returns(true);
            A.CallTo(() => configuracion.leerParametro(A<string>.Ignored, Parametros.Claves.AlmacenPedidoVta)).Returns("REI");
        }

        private static InscripcionEventoModel Inscripcion(bool puede, bool hecho = false) => new()
        {
            Id = 33, EventoId = 7, Evento = "Masterclass Cloasma", Empresa = "1", Cliente = "15191", Contacto = "0", Nombre = "LA CLIENTA",
            Estado = InscripcionEventoModel.FACTURADA, EstadoTexto = "Facturada", PuedePasarCursoACupon = puede, CursoPasadoACupon = hecho,
            FacturaRectificativaCursoACupon = hecho ? "RC2600010" : null, FacturaCuponCursoACupon = hecho ? "NV2600123" : null
        };

        private async Task<MantenimientoEventosViewModel> Pantalla(params InscripcionEventoModel[] inscritos)
        {
            A.CallTo(() => eventos.LeerEventos(false)).Returns(new List<EventoModel>
            {
                new() { Id = 7, Empresa = "1", Titulo = "Masterclass Cloasma", Fecha = DateTime.Today.AddDays(-3), ImporteSenal = 100, Activo = true, Almacen = "REI" }
            });
            A.CallTo(() => eventos.LeerInscripciones(7)).Returns(inscritos.ToList());
            var vm = new MantenimientoEventosViewModel(eventos, configuracion, dialogos);
            await vm.CargarAsync();
            vm.Seleccionado = vm.Eventos.Single();
            await vm.CargarInscripcionesAsync();
            vm.InscripcionSeleccionada = vm.Inscripciones.First();
            return vm;
        }

        private static ResultadoCursoACuponModel Ensayo() => new()
        {
            InscripcionId = 33, Ensayo = true, Evento = "Masterclass Cloasma", Cliente = "15191", Contacto = "0",
            FacturaCurso = new DocumentoCursoACuponModel { Empresa = "1", Numero = "CV2600700", Serie = "CV", Fecha = new DateTime(2026, 11, 5), Importe = 100m },
            Rectificativa = new DocumentoCursoACuponModel { Empresa = "1", Serie = "RC", Importe = -100m },
            FacturaCupon = new FacturaCuponCursoACuponModel { Empresa = "1", Serie = "NV", Base = 82.64m, PorcentajeIva = 21, Iva = 17.35m, Total = 99.99m, Importe = 99.99m },
            Extracto = new ExtractoCursoACuponModel { EstadoLiquidacion = "Pendiente", Texto = "Se liquidan entre sí: quedan −0,01 € a favor de la clienta." },
            Cupon = new CuponCursoACuponModel { Codigo = "EVT-ABC", Importe = 100m, Estado = "Usado", Texto = "Cupón EVT-ABC, usado en el pedido 930001." },
            Aviso = "El curso deja de facturarse exento y pasa a llevar IVA: Nueva Visión ingresa 17,35 € de IVA que antes no ingresaba.",
            Mensaje = "El cliente factura a fin de mes: estas dos facturas saldrán hoy."
        };

        private static ResultadoCursoACuponModel Hecho()
        {
            ResultadoCursoACuponModel hecho = Ensayo();
            hecho.Ensayo = false;
            hecho.Estado = "Hecho";
            hecho.Rectificativa.Numero = "RC2600010";
            hecho.FacturaCupon.Numero = "NV2600123";
            hecho.Extracto.Texto = "Liquidadas entre sí.";
            hecho.Mensaje = null;
            return hecho;
        }

        private void DialogoDevuelve(ResultadoBoton boton) =>
            A.CallTo(() => dialogos.ShowDialogAsync(CursoACuponDialogViewModel.NOMBRE, A<ParametrosDialogo>.Ignored))
                .Returns(new ResultadoDialogo(boton));

        [TestMethod]
        public async Task ElBoton_SoloSiLaApiLoPermite()
        {
            var vm = await Pantalla(Inscripcion(puede: true));
            Assert.IsTrue(vm.VePasarCursoACupon);
            Assert.IsTrue(vm.PasarCursoACuponCommand.CanExecute(null));

            var otra = await Pantalla(Inscripcion(puede: false));
            Assert.IsFalse(otra.VePasarCursoACupon);
            Assert.IsFalse(otra.PasarCursoACuponCommand.CanExecute(null));
        }

        [TestMethod]
        public void ApiVieja_SinLosCamposNuevos_NadaCambia()
        {
            // El JSON de una API de antes: sin PuedePasarCursoACupon ni CursoPasadoACupon
            var leida = JsonConvert.DeserializeObject<InscripcionEventoModel>("{\"Id\":33,\"Estado\":\"Facturada\"}");

            Assert.IsFalse(leida.PuedePasarCursoACupon);
            Assert.IsFalse(leida.CursoPasadoACupon);
            Assert.AreEqual(string.Empty, leida.TextoCursoACupon);
        }

        [TestMethod]
        public async Task Cancelar_SoloSeHaceElEnsayo()
        {
            var vm = await Pantalla(Inscripcion(puede: true));
            A.CallTo(() => eventos.PasarCursoACupon(33, true)).Returns(Ensayo());
            DialogoDevuelve(ResultadoBoton.Cancel);

            await vm.PasarCursoACuponAsync();

            A.CallTo(() => eventos.PasarCursoACupon(33, true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => eventos.PasarCursoACupon(33, false)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowDialogAsync(CursoACuponDialogViewModel.NOMBRE, A<ParametrosDialogo>.That.Matches(p =>
                p.GetValue<ResultadoCursoACuponModel>(CursoACuponDialogViewModel.PARAMETRO_ENSAYO).InscripcionId == 33))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, errores.Count);
        }

        [TestMethod]
        public async Task HacerLasDosFacturas_LlamaDeVerdad_EnsenaLosNumeros_YRecargaLaFila()
        {
            var vm = await Pantalla(Inscripcion(puede: true));
            A.CallTo(() => eventos.PasarCursoACupon(33, true)).Returns(Ensayo());
            A.CallTo(() => eventos.PasarCursoACupon(33, false)).Returns(Hecho());
            DialogoDevuelve(ResultadoBoton.OK);
            A.CallTo(() => eventos.LeerInscripciones(7)).Returns(new List<InscripcionEventoModel> { Inscripcion(puede: false, hecho: true) });

            await vm.PasarCursoACuponAsync();

            A.CallTo(() => eventos.PasarCursoACupon(33, false)).MustHaveHappenedOnceExactly();
            string aviso = notificaciones.Single();
            StringAssert.Contains(aviso, "RC2600010");
            StringAssert.Contains(aviso, "NV2600123");
            StringAssert.Contains(aviso, "Liquidadas entre sí.");
            InscripcionEventoModel fila = vm.Inscripciones.Single();
            Assert.IsTrue(fila.CursoPasadoACupon);
            Assert.AreEqual("Pasado a cupón con IVA: rectificativa RC2600010 y factura NV2600123.", fila.TextoCursoACupon);
            Assert.IsFalse(vm.VePasarCursoACupon, "Ya hecho: en lugar del botón, los dos números en la fila");
        }

        [TestMethod]
        public async Task ErrorDeLaApi_EnElEnsayo_SeEnsenaTalCual_YNoSeAbreElDialogo()
        {
            var vm = await Pantalla(Inscripcion(puede: true));
            A.CallTo(() => eventos.PasarCursoACupon(33, true)).ThrowsAsync(new Exception("La factura del curso ya tiene una rectificativa: no se puede pasar a cupón."));

            await vm.PasarCursoACuponAsync();

            CollectionAssert.AreEqual(new[] { "La factura del curso ya tiene una rectificativa: no se puede pasar a cupón." }, errores);
            A.CallTo(() => dialogos.ShowDialogAsync(A<string>.Ignored, A<ParametrosDialogo>.Ignored)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ErrorDeLaApi_AlHacerlo_SeEnsenaTalCual_YSeRecarga()
        {
            var vm = await Pantalla(Inscripcion(puede: true));
            A.CallTo(() => eventos.PasarCursoACupon(33, true)).Returns(Ensayo());
            A.CallTo(() => eventos.PasarCursoACupon(33, false)).ThrowsAsync(new Exception("Otro proceso está pasando este curso a cupón. Inténtelo dentro de un momento."));
            DialogoDevuelve(ResultadoBoton.OK);
            Fake.ClearRecordedCalls(eventos);

            await vm.PasarCursoACuponAsync();

            CollectionAssert.AreEqual(new[] { "Otro proceso está pasando este curso a cupón. Inténtelo dentro de un momento." }, errores);
            A.CallTo(() => eventos.LeerInscripciones(7)).MustHaveHappened();
            Assert.AreEqual(0, notificaciones.Count);
        }

        [TestMethod]
        public async Task YaHecho_NoSeAbreElDialogo_SeDicenLosNumeros()
        {
            var vm = await Pantalla(Inscripcion(puede: true));
            ResultadoCursoACuponModel yaHecho = Hecho();
            yaHecho.YaHecho = true;
            A.CallTo(() => eventos.PasarCursoACupon(33, true)).Returns(yaHecho);

            await vm.PasarCursoACuponAsync();

            A.CallTo(() => dialogos.ShowDialogAsync(A<string>.Ignored, A<ParametrosDialogo>.Ignored)).MustNotHaveHappened();
            A.CallTo(() => eventos.PasarCursoACupon(33, false)).MustNotHaveHappened();
            StringAssert.Contains(notificaciones.Single(), "RC2600010");
        }

        // ---------------- El diálogo ----------------

        [TestMethod]
        public void Dialogo_EnsenaLoQueHaria_YLosAvisosBienVisibles()
        {
            var dialogo = new CursoACuponDialogViewModel();
            dialogo.OnDialogOpened(new ParametrosDialogo { { CursoACuponDialogViewModel.PARAMETRO_ENSAYO, Ensayo() } });

            Assert.AreEqual("Curso «Masterclass Cloasma» de 15191/0", dialogo.Cabecera);
            StringAssert.Contains(dialogo.Ensayo.TextoFacturaCurso, "CV2600700");
            StringAssert.Contains(dialogo.Ensayo.TextoFacturaCurso, "05/11/2026");
            Assert.AreEqual("la rectificativa (serie RC), -100,00 €.", dialogo.Ensayo.TextoRectificativa.Replace('−', '-'));
            Assert.AreEqual("la factura nueva (serie NV): base 82,64 €, IVA 21 % 17,35 €, total 99,99 €.", dialogo.Ensayo.TextoFacturaCupon);
            Assert.IsTrue(dialogo.HayAvisos);
            CollectionAssert.AreEqual(new[]
            {
                "El curso deja de facturarse exento y pasa a llevar IVA: Nueva Visión ingresa 17,35 € de IVA que antes no ingresaba.",
                "El cliente factura a fin de mes: estas dos facturas saldrán hoy."
            }, dialogo.Avisos);
        }

        [TestMethod]
        public void Dialogo_SoloHacerDevuelveOK()
        {
            var dialogo = new CursoACuponDialogViewModel();
            dialogo.OnDialogOpened(new ParametrosDialogo { { CursoACuponDialogViewModel.PARAMETRO_ENSAYO, Ensayo() } });
            var resultados = new List<ResultadoBoton>();
            dialogo.RequestClose += r => resultados.Add(r.Result);

            dialogo.CancelarCommand.Execute(null);
            dialogo.HacerCommand.Execute(null);

            CollectionAssert.AreEqual(new[] { ResultadoBoton.Cancel, ResultadoBoton.OK }, resultados);
        }

        [TestMethod]
        public void Avisos_NoSeRepiten_YLlevanElDelCuponYElDeFinDeMes()
        {
            ResultadoCursoACuponModel ensayo = Ensayo();
            ensayo.AvisoFinDeMes = "El cliente factura a fin de mes: estas dos facturas saldrán hoy.";
            ensayo.Cupon.Aviso = "El cupón todavía no se ha usado: el cargo se compensará cuando lo use.";

            CollectionAssert.AreEqual(new[]
            {
                ensayo.Aviso,
                "El cliente factura a fin de mes: estas dos facturas saldrán hoy.",
                "El cupón todavía no se ha usado: el cargo se compensará cuando lo use."
            }, ensayo.Avisos, "El Mensaje repite el de fin de mes: no sale dos veces");
        }

        // ---------------- Los errores del servicio ----------------

        [TestMethod]
        public void ErrorCursoACupon_ElMensajeDeLaApiTalCual()
        {
            Exception ex = EventosService.ErrorCursoACupon(409,
                "{\"error\":{\"code\":\"CURSO_A_CUPON_SIN_FACTURA\",\"message\":\"El curso todavía no está facturado.\"}}");
            Assert.AreEqual("El curso todavía no está facturado.", ex.Message);

            Assert.AreEqual("No tiene permiso.", EventosService.ErrorCursoACupon(403, "{\"Message\":\"No tiene permiso.\"}").Message);
            Assert.AreEqual("Falta el script.", EventosService.ErrorCursoACupon(503, "{\"error\":{\"message\":\"Falta el script.\"}}").Message);
            Assert.IsNull(EventosService.ErrorCursoACupon(403, "{\"Message\":\"Authorization has been denied for this request.\"}"),
                "Sin mensaje útil, el tratamiento de siempre");
        }
    }
}
