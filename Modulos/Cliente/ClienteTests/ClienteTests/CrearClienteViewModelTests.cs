using System;
using System.Collections.Generic;
using System.ComponentModel;
using FakeItEasy;
using CommunityToolkit.Mvvm.Messaging;
using Nesto.Modulos.Cliente;
using Xceed.Wpf.Toolkit;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;

namespace ClienteTests
{
    [TestClass]
    public class CrearClienteViewModelTests
    {
        private IServicioNavegacion Navegacion { get; }
        private IConfiguracion Configuracion { get; }
        private IClienteService Servicio { get; }
        private IMessenger Messenger { get; }
        private IServicioDialogos DialogService { get; }
        public CrearClienteViewModelTests()
        {
            Navegacion = A.Fake<IServicioNavegacion>();
            Configuracion = A.Fake<IConfiguracion>();
            Servicio = A.Fake<IClienteService>();
            Messenger = new WeakReferenceMessenger();
            DialogService = A.Fake<IServicioDialogos>();
        }

        // Nesto#436: país de la dirección (puede diferir del fiscal)

        [TestMethod]
        public void CambiarElPaisFiscal_ArrastraElPaisDeLaDireccion_PeroNoAlReves()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            vm.ClientePais = "DE";
            Assert.AreEqual("DE", vm.ClientePaisDireccion, "Por defecto la dirección está en el país fiscal");

            vm.ClientePaisDireccion = "FR"; // fiscal Alemania, vive en Francia
            Assert.AreEqual("FR", vm.ClientePaisDireccion);
            Assert.AreEqual("DE", vm.ClientePais, "Cambiar el país de la dirección no toca el fiscal");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task BuscarSugerencias_UsaElPaisDeLaDireccion()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClientePaisDireccion = "IT";

            vm.ClienteDireccionCalleNumero = "Via Roma 1";
            await System.Threading.Tasks.Task.Delay(700); // debounce de 350 ms

            A.CallTo(() => Servicio.BuscarSugerenciasDireccion("Via Roma 1", A<string>.Ignored, "IT"))
                .MustHaveHappened();
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_ConPaisEnElDetalle_AjustaElPaisDeLaDireccion()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ777", A<string>.Ignored))
                .Returns(new DireccionDetalleModel
                {
                    Calle = "Via Roma",
                    Numero = "1",
                    CodigoPostal = "20121",
                    Poblacion = "Milano",
                    Pais = "Italia",
                    PaisIso = "IT"
                });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ777" });

            Assert.AreEqual("IT", vm.ClientePaisDireccion);
            Assert.AreEqual("Via Roma, 1", vm.ClienteDireccionCalleNumero);
            Assert.AreEqual("20121", vm.ClienteCodigoPostal);
            Assert.IsTrue(vm.DireccionVerificadaPorGoogle);
            Assert.AreEqual("MILANO", vm.PoblacionGoogle);
        }

        // Nesto#627 (gemela de NestoAPI#826, sugerencia 1058): la calle y el número en el formato del país

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_Francia_UsaDireccionCalleNumeroDeLaApi()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ627FR", A<string>.Ignored))
                .Returns(new DireccionDetalleModel
                {
                    Calle = "Rue de la Paix",
                    Numero = "12",
                    DireccionCalleNumero = "12 Rue de la Paix",
                    CodigoPostal = "75002",
                    Poblacion = "Paris",
                    PaisIso = "FR"
                });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ627FR" });

            Assert.AreEqual("12 Rue de la Paix", vm.ClienteDireccionCalleNumero);
            Assert.AreEqual("FR", vm.ClientePaisDireccion);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_Espana_UsaDireccionCalleNumeroDeLaApi()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ627ES", A<string>.Ignored))
                .Returns(new DireccionDetalleModel
                {
                    Calle = "Calle Mayor",
                    Numero = "12",
                    DireccionCalleNumero = "Calle Mayor, 12",
                    CodigoPostal = "28013",
                    PaisIso = "ES"
                });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ627ES" });

            Assert.AreEqual("Calle Mayor, 12", vm.ClienteDireccionCalleNumero);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_SinDireccionCalleNumero_MontaCalleComaNumero()
        {
            // Una API anterior a NestoAPI#826 no manda el campo: se sigue montando a la española
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ627OLD", A<string>.Ignored))
                .Returns(new DireccionDetalleModel { Calle = "Rue de la Paix", Numero = "12", CodigoPostal = "75002", PaisIso = "FR" });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ627OLD" });

            Assert.AreEqual("Rue de la Paix, 12", vm.ClienteDireccionCalleNumero);
        }

        [TestMethod]
        public void DireccionDetalle_CalleNumero_PrefiereElDeLaApiYSiNoMontaElRespaldo()
        {
            Assert.AreEqual("12 Rue de la Paix", new DireccionDetalleModel { Calle = "Rue de la Paix", Numero = "12", DireccionCalleNumero = " 12 Rue de la Paix " }.CalleNumero);
            Assert.AreEqual("Rue de la Paix, 12", new DireccionDetalleModel { Calle = "Rue de la Paix", Numero = "12", DireccionCalleNumero = "  " }.CalleNumero);
            Assert.AreEqual("Avenida de Castilla", new DireccionDetalleModel { Calle = "Avenida de Castilla" }.CalleNumero);
        }

        // Nesto#409: autocompletado de direcciones (Google Places vía NestoAPI)

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_RellenaCalleNumeroYCodigoPostal()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ111", A<string>.Ignored))
                .Returns(new DireccionDetalleModel
                {
                    Calle = "Avenida de Castilla",
                    Numero = "3",
                    CodigoPostal = "28830"
                });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ111" });

            Assert.AreEqual("Avenida de Castilla, 3", vm.ClienteDireccionCalleNumero);
            Assert.AreEqual("28830", vm.ClienteCodigoPostal);
            Assert.IsFalse(vm.HaySugerenciasDireccion, "Tras seleccionar, el combo se cierra");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_SinNumero_NoDejaComaColgando()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ222", A<string>.Ignored))
                .Returns(new DireccionDetalleModel { Calle = "Avenida de Castilla", CodigoPostal = "28830" });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ222" });

            Assert.AreEqual("Avenida de Castilla", vm.ClienteDireccionCalleNumero);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_SiElDetalleFalla_NoTocaLosCampos()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion(A<string>.Ignored, A<string>.Ignored))
                .Throws(new Exception("Places no habilitado"));
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClienteCodigoPostal = "28004";

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ333" });

            Assert.AreEqual("28004", vm.ClienteCodigoPostal);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_MarcaVerificadaYBloqueaElCodigoPostal()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ555", A<string>.Ignored))
                .Returns(new DireccionDetalleModel { Calle = "Calle Mayor", Numero = "1", CodigoPostal = "28001" });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ555" });

            Assert.IsTrue(vm.DireccionVerificadaPorGoogle);
            Assert.IsFalse(vm.CodigoPostalIsEnabled, "El CP viene de Google junto a la dirección: bloqueado");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task EditarLaDireccionAMano_QuitaLaVerificacion_YEnElAltaElCodigoPostalSigueCerrado()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ555", A<string>.Ignored))
                .Returns(new DireccionDetalleModel { Calle = "Calle Mayor", Numero = "1", CodigoPostal = "28001" });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ555" });

            vm.ClienteDireccionCalleNumero = "Calle Mayor, 2"; // el usuario lo toca a mano

            Assert.IsFalse(vm.DireccionVerificadaPorGoogle);
            Assert.IsFalse(vm.CodigoPostalIsEnabled, "Corte 1 (19/11/26): al crear, el CP sale siempre de Google");
        }

        // Corte 1 (Carlos 19/11/26): al crear, el código postal sale SIEMPRE de Google; solo se teclea si Google no lo da.

        [TestMethod]
        public void AlCrear_SinDireccionDeGoogle_ElCodigoPostalNoSeTeclea()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            Assert.IsFalse(vm.CodigoPostalIsEnabled);
            StringAssert.Contains(vm.AyudaCodigoPostal, "no se escribe a mano");
        }

        [TestMethod]
        public void AlModificar_SinDireccionDeGoogle_ElCodigoPostalSigueAbiertoComoAntes()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            var avisados = new List<string>();
            vm.PropertyChanged += (s, e) => avisados.Add(e.PropertyName);

            vm.EsUnaModificacion = true;

            Assert.IsTrue(vm.CodigoPostalIsEnabled);
            CollectionAssert.Contains(avisados, nameof(vm.CodigoPostalIsEnabled), "La vista se entera al pasar a modificación");
            Assert.IsFalse(vm.AyudaCodigoPostal.Contains("no se escribe a mano"));
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaDireccion_GuardaPoblacionYProvinciaDeGoogleEnMayusculas()
        {
            // Un CP puede cubrir varias poblaciones: la de Google es la correcta para la ficha
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ666", A<string>.Ignored))
                .Returns(new DireccionDetalleModel
                {
                    Calle = "Calle Allende",
                    Numero = "35",
                    CodigoPostal = "39584",
                    Poblacion = "Allende",
                    Provincia = "Cantabria"
                });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ666" });

            Assert.AreEqual("ALLENDE", vm.PoblacionGoogle);
            Assert.AreEqual("CANTABRIA", vm.ProvinciaGoogle);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task EditarLaDireccionAMano_DescartaLaPoblacionYProvinciaDeGoogle()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ666", A<string>.Ignored))
                .Returns(new DireccionDetalleModel { Calle = "Calle Allende", Numero = "35", CodigoPostal = "39584", Poblacion = "Allende", Provincia = "Cantabria" });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ666" });

            vm.ClienteDireccionCalleNumero = "Calle Allende, 36"; // editado a mano

            Assert.IsNull(vm.PoblacionGoogle);
            Assert.IsNull(vm.ProvinciaGoogle);
        }

        [TestMethod]
        public void MoverSeleccionSugerencias_ConFlechas_RecorreLaListaSinSalirse()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            var s1 = new SugerenciaDireccionModel { PlaceId = "1" };
            var s2 = new SugerenciaDireccionModel { PlaceId = "2" };
            vm.SugerenciasDireccion.Add(s1);
            vm.SugerenciasDireccion.Add(s2);
            vm.HaySugerenciasDireccion = true;

            vm.MoverSeleccionSugerencias(1);   // sin resaltado previo → la primera
            Assert.AreSame(s1, vm.SugerenciaDireccionSeleccionada);

            vm.MoverSeleccionSugerencias(1);   // baja a la segunda
            Assert.AreSame(s2, vm.SugerenciaDireccionSeleccionada);

            vm.MoverSeleccionSugerencias(1);   // en la última, no se sale
            Assert.AreSame(s2, vm.SugerenciaDireccionSeleccionada);

            vm.MoverSeleccionSugerencias(-1);  // sube
            Assert.AreSame(s1, vm.SugerenciaDireccionSeleccionada);

            vm.MoverSeleccionSugerencias(-1);  // en la primera, no se sale
            Assert.AreSame(s1, vm.SugerenciaDireccionSeleccionada);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaSeleccionada_ConResaltada_AplicaYDevuelveTrue()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ444", A<string>.Ignored))
                .Returns(new DireccionDetalleModel { Calle = "Calle Mayor", Numero = "1", CodigoPostal = "28001" });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            var sugerencia = new SugerenciaDireccionModel { PlaceId = "ChIJ444" };
            vm.SugerenciasDireccion.Add(sugerencia);
            vm.HaySugerenciasDireccion = true;
            vm.SugerenciaDireccionSeleccionada = sugerencia; // solo resalta, NO aplica

            Assert.IsNull(vm.ClienteCodigoPostal, "Resaltar no debe aplicar nada");

            bool aplicada = await vm.AplicarSugerenciaSeleccionadaAsync();

            Assert.IsTrue(aplicada);
            Assert.AreEqual("Calle Mayor, 1", vm.ClienteDireccionCalleNumero);
            Assert.AreEqual("28001", vm.ClienteCodigoPostal);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AplicarSugerenciaSeleccionada_SinResaltada_DevuelveFalseSinLlamarAlServicio()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.HaySugerenciasDireccion = true;

            bool aplicada = await vm.AplicarSugerenciaSeleccionadaAsync();

            Assert.IsFalse(aplicada);
            A.CallTo(() => Servicio.LeerDetalleDireccion(A<string>.Ignored, A<string>.Ignored)).MustNotHaveHappened();
        }

        [TestMethod]
        public void CrearClienteViewModel_AlCambiarElNif_BloqueaElNombreSiEsUnCif()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            vm.ClienteNif = "B111";

            Assert.IsFalse(vm.NombreIsEnabled);
        }

        [TestMethod]
        public void CrearClienteViewModel_AlCambiarElNif_NoBloqueaElNombreSiNoEsUnCif()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            vm.ClienteNif = "530021-A";

            Assert.IsTrue(vm.NombreIsEnabled);
        }

        [TestMethod]
        public void CrearClienteViewModel_AlCambiarElNif_NoBloqueaElNombreSiEsUnNie()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            vm.ClienteNif = "X/78787";

            Assert.IsTrue(vm.NombreIsEnabled);
        }

        [TestMethod]
        public void CrearClienteViewModel_AlCambiarElNif_SeActualizaNombreIsEnabled()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            int vecesSeHaLlamado = 0;
            vm.PropertyChanged += delegate (object sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == "NombreIsEnabled")
                {
                    vecesSeHaLlamado++;
                }
            };

            vm.ClienteNif = "X";

            Assert.AreEqual(1, vecesSeHaLlamado);
        }

        [TestMethod]
        public void CrearClienteViewModel_AlCambiarElNif_SeActualizaSePuedeAvanzarADatosGenerales()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            int vecesSeHaLlamado = 0;
            vm.PropertyChanged += delegate (object sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == "SePuedeAvanzarADatosGenerales")
                {
                    vecesSeHaLlamado++;
                }
            };

            vm.ClienteNif = "X";

            Assert.AreEqual(1, vecesSeHaLlamado);
        }

        [TestMethod]
        public void CrearClienteViewModel_AlCambiarElNombre_SeActualizaSePuedeAvanzarADatosGenerales()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            int vecesSeHaLlamado = 0;
            vm.PropertyChanged += delegate (object sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == "SePuedeAvanzarADatosGenerales")
                {
                    vecesSeHaLlamado++;
                }
            };

            vm.ClienteNombre = "X";

            Assert.AreEqual(1, vecesSeHaLlamado);
        }

        /*
        // Comento el test porque todos los tests con WizardPage dan error
        [TestMethod]
        public void CrearClienteViewModel_PasarADatosComision_SiOtroClienteTieneEseMovilSeNotifica()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            RespuestaDatosGeneralesClientes respuestaFake = A.Fake<RespuestaDatosGeneralesClientes>();
            ClienteTelefonoLookup clienteFake = new ClienteTelefonoLookup
            {
                Empresa = "1",
                Cliente = "12345",
                Contacto = "1",
                Nombre = "Prueba"
            };
            respuestaFake.ClientesMismoTelefono = new List<ClienteTelefonoLookup> { clienteFake };
            A.CallTo(() => Servicio.ValidarDatosGenerales(A<string>.Ignored, A<string>.Ignored, A<string>.Ignored, A<bool>.Ignored)).Returns(respuestaFake);
            WizardPage paginaActual = A.Fake<WizardPage>(); // NO FUNCIONA EL TEST PORQUE NO SÉ CÓMO CREAR EL MOCK DE WizardPage
            paginaActual.Name = CrearClienteViewModel.DATOS_GENERALES;
            WizardPage paginaSiguiente = A.Fake<WizardPage>();
            paginaSiguiente.Name = CrearClienteViewModel.DATOS_COMISIONES;
            vm.PaginaActual = paginaActual;
            // ACT
            vm.PaginaActual = paginaSiguiente;

            //Assert
            A.CallTo(() => DialogService.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustHaveHappenedOnceExactly();
        }
        */

        // NestoAPI#355: país del cliente y su efecto sobre la validación del NIF

        [TestMethod]
        public void CrearCliente_PorDefecto_ElPaisEsES()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            Assert.AreEqual("ES", vm.ClientePais);
            Assert.IsFalse(vm.EsPaisExtranjero);
        }

        [TestMethod]
        public void CrearCliente_PaisExtranjero_EsPaisExtranjeroEsTrue()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService)
            {
                ClientePais = "IT"
            };

            Assert.IsTrue(vm.EsPaisExtranjero);
            Assert.IsTrue(vm.NombreIsEnabled, "Cliente extranjero: el nombre siempre editable");
        }

        [TestMethod]
        public void CrearCliente_ExtranjeroConNombre_SePuedeAvanzarSinValidarNif()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService)
            {
                ClientePais = "IT",
                ClienteNif = "IT0280027",
                ClienteNombre = "RPF SRL"
            };

            Assert.IsTrue(vm.SePuedeAvanzarADatosGenerales,
                "Con país extranjero y nombre basta para avanzar; no se valida el NIF contra la AEAT");
        }

        [TestMethod]
        public void CrearCliente_ExtranjeroSinNombre_NoSePuedeAvanzar()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService)
            {
                ClientePais = "IT",
                ClienteNif = "IT0280027"
            };

            Assert.IsFalse(vm.SePuedeAvanzarADatosGenerales, "Un cliente extranjero necesita al menos el nombre");
        }

        // NestoAPI#388: con el certificado de la AEAT caducado el censo no puede decirnos la
        // razon social, asi que el campo del nombre (oculto para las personas juridicas) tiene
        // que aparecer para que lo escriba el usuario. Sin esto, el wizard mandaba "UNDEFINED"
        // y ese acababa siendo el nombre del cliente.
        [TestMethod]
        public void CrearCliente_CertificadoAeatCaducado_DesbloqueaElNombreAunqueSeaUnCif()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClienteNif = "B111";
            Assert.IsFalse(vm.NombreIsEnabled, "De partida, el nombre de una persona juridica lo pone el censo");

            vm.NombreLoDebeEscribirElUsuario = true;

            Assert.IsTrue(vm.NombreIsEnabled, "Sin censo al que preguntar, lo escribe el usuario");
        }

        [TestMethod]
        public void CrearCliente_AlMarcarQueElNombreLoEscribeElUsuario_AvisaALaVista()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClienteNif = "B111";
            int vecesSeHaLlamado = 0;
            vm.PropertyChanged += delegate (object sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(vm.NombreIsEnabled))
                {
                    vecesSeHaLlamado++;
                }
            };

            vm.NombreLoDebeEscribirElUsuario = true;

            Assert.AreEqual(1, vecesSeHaLlamado, "El TextBox del nombre esta oculto por binding: hay que refrescarlo");
        }

        // NestoAPI#388: al importar el certificado renovado todo tiene que volver a ser como
        // antes SIN reiniciar Nesto. Si el flag se quedara pegado, el wizard seguiria mandando a
        // la AEAT el nombre tecleado a mano (que casi nunca coincide con el censal) y el alta se
        // rechazaria.
        [TestMethod]
        public void CrearCliente_TrasElModoDegradado_AlCambiarElNifVuelveABloquearseElNombre()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClienteNif = "B111";
            vm.NombreLoDebeEscribirElUsuario = true;
            Assert.IsTrue(vm.NombreIsEnabled);

            vm.ClienteNif = "B222";

            Assert.IsFalse(vm.NombreLoDebeEscribirElUsuario, "NIF nuevo, censo por preguntar");
            Assert.IsFalse(vm.NombreIsEnabled, "El nombre vuelve a ponerlo Hacienda");
        }

        // NestoAPI#388: secuencia completa del alta de una S.L. con el certificado caducado.
        // Al teclear el CIF el campo Nombre se esconde (lo pone el censo) pero Siguiente SI se
        // puede pulsar; tras la respuesta en modo degradado el campo reaparece vacio y Siguiente
        // se bloquea hasta que el usuario escribe el nombre.
        [TestMethod]
        public void CrearCliente_SlConCertificadoCaducado_SecuenciaCompletaDelAlta()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            vm.ClienteNif = "B12345674";
            Assert.IsFalse(vm.NombreIsEnabled, "Con un CIF el nombre lo pone el censo: se esconde");
            Assert.IsTrue(vm.SePuedeAvanzarADatosGenerales, "Pero se puede pulsar Siguiente, que es lo que dispara la consulta");

            // Respuesta del servidor en modo degradado
            vm.NombreLoDebeEscribirElUsuario = true;
            vm.ClienteNombre = string.Empty;

            Assert.IsTrue(vm.NombreIsEnabled, "Sin censo, el campo reaparece para que lo escriba el usuario");
            Assert.IsFalse(vm.SePuedeAvanzarADatosGenerales, "Y no se puede seguir con el nombre vacio");

            vm.ClienteNombre = "PELUQUERIA EJEMPLO SL";

            Assert.IsTrue(vm.SePuedeAvanzarADatosGenerales, "Con el nombre escrito a mano, el alta continua");
        }
            // Nesto#432: días que el cliente cierra, como 5 checkboxes L..V sobre la cadena de la API

        [TestMethod]
        public void DiasEnServir_PorDefecto_AbreTodosLosDias()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            Assert.AreEqual("11111", vm.DiasEnServir);
            Assert.IsTrue(vm.SirveLunes && vm.SirveMartes && vm.SirveMiercoles && vm.SirveJueves && vm.SirveViernes);
        }

        [TestMethod]
        public void DiasEnServir_AlCargarLaCadena_MarcaLosCheckboxes()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            vm.DiasEnServir = "01110"; // cierra lunes y viernes

            Assert.IsFalse(vm.SirveLunes);
            Assert.IsTrue(vm.SirveMartes);
            Assert.IsTrue(vm.SirveMiercoles);
            Assert.IsTrue(vm.SirveJueves);
            Assert.IsFalse(vm.SirveViernes);
        }

        [TestMethod]
        public void DiasEnServir_AlDesmarcarUnDia_CambiaLaCadenaYAvisa()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            var avisados = new List<string>();
            vm.PropertyChanged += (s, e) => avisados.Add(e.PropertyName);

            vm.SirveMartes = false;

            Assert.AreEqual("10111", vm.DiasEnServir);
            CollectionAssert.Contains(avisados, nameof(vm.SirveMartes));
            CollectionAssert.Contains(avisados, nameof(vm.DiasEnServir));
        }


        // Nesto#480 / NestoAPI#499: la dirección de Google se SELECCIONA, no se escribe

        private CrearClienteViewModel ConDireccionElegidaDeGoogleAsync_Preparar()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ480", A<string>.Ignored))
                .Returns(new DireccionDetalleModel { Calle = "Calle Mayor", Numero = "1", CodigoPostal = "28001" });
            // Nesto#643: «¿Qué es?» también es obligatorio; aquí se prueba la dirección, así que va ya contestado.
            return new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService) { ClienteTipoLugar = "Casa" };
        }

        [TestMethod]
        public async System.Threading.Tasks.Task AlElegirUnaSugerencia_LaDireccionQuedaDeSoloLectura()
        {
            var vm = ConDireccionElegidaDeGoogleAsync_Preparar();
            Assert.IsFalse(vm.DireccionEsSoloLectura, "Mientras se busca se puede escribir");

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ480" });

            Assert.IsTrue(vm.DireccionEsSoloLectura);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task BorrarLaDireccion_ReabreElCampo_YPideElFocoParaBuscarOtra()
        {
            var vm = ConDireccionElegidaDeGoogleAsync_Preparar();
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ480" });
            bool pidioFoco = false;
            vm.FocoEnDireccionSolicitado += (s, e) => pidioFoco = true;

            vm.LimpiarDireccionCalleNumeroCommand.Execute(null);

            Assert.AreEqual(string.Empty, vm.ClienteDireccionCalleNumero);
            Assert.IsFalse(vm.DireccionVerificadaPorGoogle);
            Assert.IsFalse(vm.DireccionEsSoloLectura, "Reabierto para buscar otra");
            Assert.IsFalse(vm.CodigoPostalIsEnabled, "Corte 1 (19/11/26): el CP llegará con la dirección que se elija");
            Assert.IsTrue(pidioFoco);
        }

        [TestMethod]
        public void SinDireccionElegidaDeGoogle_NoSePuedeCrearElCliente()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            vm.ClienteDireccionCalleNumero = "Calle inventada, 3"; // tecleada a mano

            Assert.IsFalse(vm.SePuedeCrearCliente);
            Assert.IsTrue(vm.NoSePuedeCrearCliente);
            StringAssert.Contains(vm.MotivoNoSePuedeCrearCliente, "Google");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task ConDireccionElegidaDeGoogle_SePuedeCrearElCliente()
        {
            var vm = ConDireccionElegidaDeGoogleAsync_Preparar();

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ480" });

            Assert.IsTrue(vm.SePuedeCrearCliente);
            Assert.IsNull(vm.MotivoNoSePuedeCrearCliente);
        }

        // Novedad 482 (Laura, 05/10/26): «Av. Infante Dom Henrique 968, Vila do Conde, Portugal».
        // Google da calle, número y población pero NO código postal: la dirección SÍ se ha elegido de
        // la lista, así que no puede salir el aviso de «escrita a mano»; el CP se teclea.
        private CrearClienteViewModel ConDireccionDeGoogleSinCodigoPostal_Preparar()
        {
            A.CallTo(() => Servicio.LeerDetalleDireccion("ChIJ482", A<string>.Ignored))
                .Returns(new DireccionDetalleModel
                {
                    Calle = "Avenida Infante Dom Henrique",
                    Numero = "968",
                    Poblacion = "Vila do Conde",
                    Provincia = "Vila do Conde",
                    PaisIso = "PT"
                });
            return new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService) { ClienteTipoLugar = "Casa" }; // Nesto#643
        }

        [TestMethod]
        public async System.Threading.Tasks.Task DireccionDeGoogleSinCodigoPostal_CuentaComoElegida_YDejaTeclearElCodigoPostal()
        {
            var vm = ConDireccionDeGoogleSinCodigoPostal_Preparar();

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ482" });

            Assert.IsTrue(vm.DireccionVerificadaPorGoogle, "Se eligió de la lista de Google");
            Assert.IsTrue(vm.DireccionEsSoloLectura);
            Assert.IsTrue(vm.CodigoPostalIsEnabled, "Google no lo da: hay que teclearlo");
            Assert.AreEqual("VILA DO CONDE", vm.PoblacionGoogle);
            Assert.AreEqual("PT", vm.ClientePaisDireccion);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task DireccionDeGoogleSinCodigoPostal_HastaTeclearloPideElCodigoPostal_NoDiceQueSeEscribioAMano()
        {
            var vm = ConDireccionDeGoogleSinCodigoPostal_Preparar();

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ482" });

            Assert.IsFalse(vm.SePuedeCrearCliente);
            StringAssert.Contains(vm.MotivoNoSePuedeCrearCliente, "código postal");
            Assert.IsFalse(vm.MotivoNoSePuedeCrearCliente.Contains("a mano"), "La dirección no se escribió a mano");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task DireccionDeGoogleSinCodigoPostal_TeclearElCodigoPostal_NoQuitaLaVerificacion()
        {
            var vm = ConDireccionDeGoogleSinCodigoPostal_Preparar();
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ482" });

            vm.ClienteCodigoPostal = "4480-160";

            Assert.IsTrue(vm.DireccionVerificadaPorGoogle);
            Assert.IsTrue(vm.SePuedeCrearCliente);
            Assert.IsNull(vm.MotivoNoSePuedeCrearCliente);
            Assert.IsTrue(vm.CodigoPostalIsEnabled, "Se puede corregir si se ha tecleado mal");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task DireccionDeGoogleSinCodigoPostal_SiDespuesSeEscribeLaDireccionAMano_VuelveElAvisoDeSiempre()
        {
            var vm = ConDireccionDeGoogleSinCodigoPostal_Preparar();
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ482" });
            vm.ClienteCodigoPostal = "4480-160";

            vm.LimpiarDireccionCalleNumeroCommand.Execute(null);
            vm.ClienteDireccionCalleNumero = "Rua inventada, 3";

            Assert.IsFalse(vm.DireccionVerificadaPorGoogle);
            StringAssert.Contains(vm.MotivoNoSePuedeCrearCliente, "a mano");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task DireccionDeGoogleSinCodigoPostal_LaAyudaDelCodigoPostalDiceQueHayQueEscribirlo()
        {
            var vm = ConDireccionDeGoogleSinCodigoPostal_Preparar();

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ482" });

            StringAssert.Contains(vm.AyudaCodigoPostal, "Google no tiene el código postal");
            Assert.IsFalse(vm.AyudaCodigoPostal.Contains("viene de la dirección"), "Aquí el CP no viene de Google");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task DireccionDeGoogleConCodigoPostal_LaAyudaDelCodigoPostalDiceQueVieneDeLaDireccion()
        {
            var vm = ConDireccionElegidaDeGoogleAsync_Preparar();

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ480" });

            StringAssert.Contains(vm.AyudaCodigoPostal, "viene de la dirección seleccionada");
        }

        [TestMethod]
        public void SinDireccionDeGoogle_LaAyudaDelCodigoPostalNoDiceQueVieneDeGoogle()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            Assert.IsFalse(vm.AyudaCodigoPostal.Contains("viene de la dirección"));
        }

        [TestMethod]
        public async System.Threading.Tasks.Task DireccionDeGoogleConCodigoPostal_ElCodigoPostalSigueBloqueado()
        {
            // Lo de siempre no cambia: con CP de Google, bloqueado y verificado
            var vm = ConDireccionElegidaDeGoogleAsync_Preparar();

            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ480" });

            Assert.IsFalse(vm.CodigoPostalIsEnabled);
            Assert.IsTrue(vm.SePuedeCrearCliente);
        }

        [TestMethod]
        public void SinNingunaDireccion_SePuedeCrear_PorqueNoHayNadaQueVerificar()
        {
            // Contactos de cobro y altas parciales: misma regla que el servidor (NestoAPI#499).
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            Assert.IsTrue(vm.SePuedeCrearCliente);
        }

        [TestMethod]
        public void EnUnaModificacion_NoSeExigeLaDireccionVerificada()
        {
            // Las fichas de años atrás tienen la dirección tecleada: el servidor tampoco las rechaza.
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClienteDireccion = "CALLE DE TODA LA VIDA, 7";

            Assert.IsFalse(vm.SePuedeCrearCliente, "Como alta sí se exige");

            vm.EsUnaModificacion = true;

            Assert.IsTrue(vm.SePuedeCrearCliente);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task CrearCliente_MandaDireccionVerificadaAlServidor()
        {
            // NestoAPI#499 rechaza el alta si este flag no viaja a true, asi que tiene que ir.
            var vm = ConDireccionElegidaDeGoogleAsync_Preparar();
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ480" });
            vm.ClienteDireccion = "CALLE MAYOR, 1";

            vm.CrearClienteCommand.Execute(null);
            await System.Threading.Tasks.Task.Delay(300);

            A.CallTo(() => Servicio.CrearCliente(A<ClienteCrear>.That.Matches(c => c.DireccionVerificada)))
                .MustHaveHappened();
        }

        [TestMethod]
        public async System.Threading.Tasks.Task CrearCliente_ConLaDireccionTecleada_NiSiquieraLlamaAlServidor()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClienteDireccion = "CALLE INVENTADA, 3";

            vm.CrearClienteCommand.Execute(null);
            await System.Threading.Tasks.Task.Delay(300);

            A.CallTo(() => Servicio.CrearCliente(A<ClienteCrear>.Ignored)).MustNotHaveHappened();
        }

        [TestMethod]
        public async System.Threading.Tasks.Task ModificarCliente_EnviaClienteCreadoPorElMessenger()
        {
            // Nesto#490 (4C.1): el selector de direcciones y la plantilla se enteran por el IMessenger
            // (antes ClienteCreadoEvent de Prism). Al modificar se manda el mismo mensaje que al crear.
            var modificado = new Nesto.Models.Nesto.Models.Clientes { Empresa = "1", Nº_Cliente = "15191", Contacto = "0" };
            A.CallTo(() => Servicio.ModificarCliente(A<ClienteCrear>.Ignored)).Returns(modificado);
            var recibidos = new List<Nesto.Models.Nesto.Models.Clientes>();
            Messenger.Register<Nesto.Infrastructure.Events.ClienteCreadoMensaje>(this, (r, m) => recibidos.Add(m.Value));
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.EsUnaModificacion = true;
            vm.ClienteDireccion = "CALLE DE TODA LA VIDA, 7";

            vm.CrearClienteCommand.Execute(null);
            await System.Threading.Tasks.Task.Delay(300);

            Assert.AreEqual(1, recibidos.Count);
            Assert.AreSame(modificado, recibidos[0]);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task ModificarCliente_DireccionEnOtroPais_MandaElPaisDeLaDireccionYNoCambiaElFiscal()
        {
            // Incidencia 1762 (Reina, 22/12/26): ficha con país ES y dirección en Berlín (CP 13156). Solo viajaba el país fiscal y la
            // API trataba el código postal como español: «No existe el código postal».
            var modificado = new Nesto.Models.Nesto.Models.Clientes { Empresa = "1", Nº_Cliente = "39292", Contacto = "0" };
            A.CallTo(() => Servicio.ModificarCliente(A<ClienteCrear>.Ignored)).Returns(modificado);
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.EsUnaModificacion = true;
            vm.ClientePais = "ES";
            vm.ClientePaisDireccion = "DE";
            vm.ClienteDireccion = "MUSTERSTRASSE 7";

            vm.CrearClienteCommand.Execute(null);
            await System.Threading.Tasks.Task.Delay(300);

            A.CallTo(() => Servicio.ModificarCliente(A<ClienteCrear>.That.Matches(c => c.PaisDireccion == "DE" && c.Pais == "ES")))
                .MustHaveHappenedOnceExactly();
        }

        // NestoAPI#541: cerrar un día con pedidos ya en picking → la API no guarda hasta que el usuario acepte avisar a almacén

        // ShowConfirmationAnswer devuelve true solo si el usuario pulsa Aceptar.
        private void ElUsuarioContesta(ResultadoBoton respuesta)
        {
            A.CallTo(() => DialogService.ShowConfirmationAnswer(A<string>._, A<string>._))
                .Returns(respuesta == ResultadoBoton.OK);
        }

        private CrearClienteViewModel VmModificando()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.EsUnaModificacion = true;
            vm.ClienteDireccion = "CALLE DE TODA LA VIDA, 7";
            return vm;
        }

        [TestMethod]
        public async System.Threading.Tasks.Task ModificarCliente_DiasConPicking_SiAceptaAvisarAAlmacen_RepiteElPutConfirmado()
        {
            var modificado = new Nesto.Models.Nesto.Models.Clientes { Empresa = "1", Nº_Cliente = "27120", Contacto = "3" };
            A.CallTo(() => Servicio.ModificarCliente(A<ClienteCrear>.That.Matches(c => !c.ConfirmarDiasEnServirConPicking)))
                .Throws(new DiasEnServirConPickingException("El pedido 925633 ya está en preparación… ¿Avisamos a almacén?", new[] { 925633 }));
            A.CallTo(() => Servicio.ModificarCliente(A<ClienteCrear>.That.Matches(c => c.ConfirmarDiasEnServirConPicking))).Returns(modificado);
            ElUsuarioContesta(ResultadoBoton.OK);
            var recibidos = new List<Nesto.Models.Nesto.Models.Clientes>();
            Messenger.Register<Nesto.Infrastructure.Events.ClienteCreadoMensaje>(this, (r, m) => recibidos.Add(m.Value));
            var vm = VmModificando();

            vm.CrearClienteCommand.Execute(null);
            await System.Threading.Tasks.Task.Delay(300);

            A.CallTo(() => Servicio.ModificarCliente(A<ClienteCrear>._)).MustHaveHappenedTwiceExactly();
            Assert.AreEqual(1, recibidos.Count, "Guardado: se avisa como en cualquier modificación");
        }

        [TestMethod]
        public async System.Threading.Tasks.Task ModificarCliente_DiasConPicking_SiNoQuiereAvisar_NoSeGuardaNada()
        {
            A.CallTo(() => Servicio.ModificarCliente(A<ClienteCrear>._))
                .Throws(new DiasEnServirConPickingException("¿Avisamos a almacén?", new[] { 925633 }));
            ElUsuarioContesta(ResultadoBoton.Cancel);
            var recibidos = new List<Nesto.Models.Nesto.Models.Clientes>();
            Messenger.Register<Nesto.Infrastructure.Events.ClienteCreadoMensaje>(this, (r, m) => recibidos.Add(m.Value));
            var vm = VmModificando();

            vm.CrearClienteCommand.Execute(null);
            await System.Threading.Tasks.Task.Delay(300);

            A.CallTo(() => Servicio.ModificarCliente(A<ClienteCrear>.That.Matches(c => c.ConfirmarDiasEnServirConPicking))).MustNotHaveHappened();
            Assert.AreEqual(0, recibidos.Count, "Nada guardado, nada que anunciar");
        }

        [TestMethod]
        public void DiasEnServirConPickingException_DesdeRespuesta_SoloConSuCodigo_YConLosPedidos()
        {
            var json = Newtonsoft.Json.Linq.JObject.Parse("{\"error\":{\"code\":\"DIAS_CON_PICKING\",\"message\":\"¿Avisamos a almacén?\",\"details\":{\"cliente\":\"27120\",\"contacto\":\"3\",\"pedidos\":[925633,925700]}}}");
            var otro = Newtonsoft.Json.Linq.JObject.Parse("{\"error\":{\"code\":\"OTRO\",\"message\":\"x\"}}");

            var ex = DiasEnServirConPickingException.DesdeRespuesta(json, "legible");

            Assert.IsNotNull(ex);
            Assert.AreEqual("¿Avisamos a almacén?", ex.Message);
            CollectionAssert.AreEqual(new[] { 925633, 925700 }, new List<int>(ex.Pedidos));
            Assert.IsNull(DiasEnServirConPickingException.DesdeRespuesta(otro, "legible"));
            Assert.IsNull(DiasEnServirConPickingException.DesdeRespuesta(null, "legible"));
        }

        [TestMethod]
        public void DiasEnServir_DatoAusenteORoto_SeMuestraComoAbreTodosLosDias()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.SirveLunes = false;

            vm.DiasEnServir = null; // cliente antiguo sin dato
            Assert.AreEqual("11111", vm.DiasEnServir);

            vm.SirveLunes = false;
            vm.DiasEnServir = "00000"; // dato roto: el picking también lo trata como abierto
            Assert.AreEqual("11111", vm.DiasEnServir);
        }

        // NestoAPI#596: el CP portugués se teclee como se teclee es el mismo: «4480-670»

        [DataTestMethod]
        [DataRow("4480 670")]
        [DataRow("4480670")]
        [DataRow("4480-670")]
        public async System.Threading.Tasks.Task CodigoPostalPortugues_AlSalirDelCampo_QuedaEnElFormatoCanonico_SinPerderLaVerificacionDeGoogle(string tecleado)
        {
            var vm = ConDireccionDeGoogleSinCodigoPostal_Preparar();
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ482" });
            vm.ClienteCodigoPostal = tecleado;

            vm.NormalizarCodigoPostal();

            Assert.AreEqual("4480-670", vm.ClienteCodigoPostal);
            Assert.IsTrue(vm.DireccionVerificadaPorGoogle, "Cambiar solo el formato no es tocar el CP");
            Assert.IsTrue(vm.SePuedeCrearCliente);
        }

        [TestMethod]
        public void CodigoPostalEspanolSinElCero_AlSalirDelCampo_SeRellena()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClienteCodigoPostal = "8850";

            vm.NormalizarCodigoPostal();

            Assert.AreEqual("08850", vm.ClienteCodigoPostal);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task ValidarDatosGenerales_ConCodigoPostalConEspacio_LoMandaYLoDejaConGuion()
        {
            A.CallTo(() => Servicio.ValidarDatosGenerales(A<string>.Ignored, A<string>.Ignored, A<string>.Ignored, A<bool>.Ignored, A<string>.Ignored))
                .Returns(new RespuestaDatosGeneralesClientes
                {
                    DireccionFormateada = "RUA DA PRAIA, 3",
                    CodigoPostal = "4480-670",
                    ClientesMismoTelefono = new List<ClienteTelefonoLookup>()
                });
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClientePaisDireccion = "PT";
            vm.ClienteDireccionCalleNumero = "Rua da Praia, 3";
            vm.ClienteCodigoPostal = "4480 670";

            await vm.GoToDatosComisiones();

            A.CallTo(() => Servicio.ValidarDatosGenerales(A<string>.Ignored, "4480-670", A<string>.Ignored, A<bool>.Ignored, "PT"))
                .MustHaveHappenedOnceExactly();
            Assert.AreEqual("4480-670", vm.ClienteCodigoPostal);
        }

        // Nesto#555 (sugerencia 770): alumna y público final en «Datos Comisiones»

        [TestMethod]
        public void MarcarAlumna_QuitaEsteticaYPeluqueria_YDejaAvanzar()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);
            vm.ClienteTieneEstetica = true;
            vm.ClienteTienePeluqueria = true;

            vm.ClienteEsAlumna = true;

            Assert.IsFalse(vm.ClienteTieneEstetica);
            Assert.IsFalse(vm.ClienteTienePeluqueria);
            Assert.IsTrue(vm.SePuedeAvanzarADatosPago, "sin estética ni peluquería, pero es alumna");
        }

        [TestMethod]
        public void AlumnaYPublico_SonExcluyentes_YEsteticaLasQuita()
        {
            var vm = new CrearClienteViewModel(Navegacion, Configuracion, Servicio, Messenger, DialogService);

            vm.ClienteEsAlumna = true;
            vm.ClienteEsPublico = true;
            Assert.IsFalse(vm.ClienteEsAlumna, "público quita alumna");
            Assert.IsTrue(vm.ClienteEsPublico);

            vm.ClienteTieneEstetica = true;
            Assert.IsFalse(vm.ClienteEsPublico, "un centro con estética no es público final");
            Assert.IsTrue(vm.ClienteTieneEstetica);
        }

        [TestMethod]
        public async System.Threading.Tasks.Task CrearCliente_Alumna_MandaLaMarcaYVendedorNV()
        {
            var vm = ConDireccionElegidaDeGoogleAsync_Preparar();
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ480" });
            vm.ClienteDireccion = "CALLE MAYOR, 1";
            vm.ClienteVendedorEstetica = "JE";
            vm.ClienteTieneEstetica = true;
            vm.ClienteEsAlumna = true;

            vm.CrearClienteCommand.Execute(null);
            await System.Threading.Tasks.Task.Delay(300);

            A.CallTo(() => Servicio.CrearCliente(A<ClienteCrear>.That.Matches(c =>
                c.Alumna && !c.Publico && !c.Estetica && !c.Peluqueria
                && c.VendedorEstetica == Constantes.Vendedores.VENDEDOR_POR_DEFECTO
                && c.VendedorPeluqueria == Constantes.Vendedores.VENDEDOR_POR_DEFECTO)))
                .MustHaveHappened();
        }

        [TestMethod]
        public async System.Threading.Tasks.Task CrearCliente_Publico_MandaLaMarca()
        {
            var vm = ConDireccionElegidaDeGoogleAsync_Preparar();
            await vm.AplicarSugerenciaDireccionAsync(new SugerenciaDireccionModel { PlaceId = "ChIJ480" });
            vm.ClienteDireccion = "CALLE MAYOR, 1";
            vm.ClienteEsPublico = true;

            vm.CrearClienteCommand.Execute(null);
            await System.Threading.Tasks.Task.Delay(300);

            A.CallTo(() => Servicio.CrearCliente(A<ClienteCrear>.That.Matches(c => c.Publico && !c.Alumna))).MustHaveHappened();
        }

    }
}
