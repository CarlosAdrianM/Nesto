using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.ViewModels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.ObjectModel;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>Buscador asesor (Carlos 18/12/26): las reglas puras de la pantalla (textos, errores y la valoración que se manda).</summary>
    [TestClass]
    public class ReglasPantallaAsesorTests
    {
        [TestMethod]
        public void Sugerencias_DesdeDosLetras()
        {
            Assert.IsFalse(ReglasPantallaAsesor.HaySugerencias(null));
            Assert.IsFalse(ReglasPantallaAsesor.HaySugerencias(" a "));
            Assert.IsTrue(ReglasPantallaAsesor.HaySugerencias("ab"));
            Assert.AreEqual("Preguntar al asesor: «crema seca»", ReglasPantallaAsesor.TextoPreguntar("  crema seca "));
        }

        [TestMethod]
        public void TextosDeLaTarjeta()
        {
            Assert.AreEqual("12 disponibles", ReglasPantallaAsesor.TextoDisponible(12));
            Assert.AreEqual("1 disponible", ReglasPantallaAsesor.TextoDisponible(1));
            Assert.AreEqual("Sin stock", ReglasPantallaAsesor.TextoDisponible(0));
            Assert.AreEqual("Sin stock", ReglasPantallaAsesor.TextoDisponible(-3));
            Assert.AreEqual(string.Empty, ReglasPantallaAsesor.TextoDisponible(null));
            Assert.IsTrue(ReglasPantallaAsesor.SinStock(0));
            Assert.IsFalse(ReglasPantallaAsesor.SinStock(null), "Si no se sabe, no se dice «Sin stock»");
            Assert.AreEqual("1.234,50 €", ReglasPantallaAsesor.TextoPrecio(1234.5m));
            Assert.AreEqual(string.Empty, ReglasPantallaAsesor.TextoPrecio(null));
            Assert.AreEqual("Ref. 40123 · 250 ml", ReglasPantallaAsesor.TextoReferencia(" 40123 ", 250, " ml "));
            Assert.AreEqual("Ref. 40123 · 1,5 l", ReglasPantallaAsesor.TextoReferencia("40123", 1.5m, "l"));
            Assert.AreEqual("Ref. 40123", ReglasPantallaAsesor.TextoReferencia("40123", null, "ml"));
        }

        [TestMethod]
        public void Duda_NoLoSabemosConParteONo()
        {
            Assert.IsTrue(ReglasPantallaAsesor.EsDuda("DUDA"));
            Assert.IsFalse(ReglasPantallaAsesor.EsDuda("recomendar"));
            Assert.IsTrue(ReglasPantallaAsesor.NoLoSabemos("parte"));
            Assert.IsTrue(ReglasPantallaAsesor.NoLoSabemos(" No "));
            Assert.IsFalse(ReglasPantallaAsesor.NoLoSabemos("si"));
            Assert.IsFalse(ReglasPantallaAsesor.NoLoSabemos(null));
        }

        [TestMethod]
        public void Marcador_ConYSinPuesto()
        {
            Assert.AreEqual("34 puntos · 3.º esta semana", ReglasPantallaAsesor.TextoMarcadorCorto(34, 3));
            Assert.AreEqual("1 punto · sin puesto todavía", ReglasPantallaAsesor.TextoMarcadorCorto(1, null));
            Assert.AreEqual("+2", ReglasPantallaAsesor.TextoGanados(2));
            Assert.AreEqual(string.Empty, ReglasPantallaAsesor.TextoGanados(0), "Nunca se anuncia una bajada ni un cero");
            Assert.AreEqual("Ha colaborado en 1 pregunta.", ReglasPantallaAsesor.TextoColaboracion(1));
            Assert.AreEqual("Lo han valorado 3 compañeros", ReglasPantallaAsesor.TextoValoradoPor(3));
        }

        [TestMethod]
        public void MensajeError_SegunElEstado()
        {
            Assert.AreEqual(ReglasPantallaAsesor.TEXTO_SIN_CONEXION, ReglasPantallaAsesor.MensajeError(0, null, null));
            Assert.AreEqual("El asesor no está disponible ahora mismo.", ReglasPantallaAsesor.MensajeError(503, "BUSCADOR_ASESOR_IA", "Algo técnico"));
            Assert.AreEqual("Ha llegado a las 20 preguntas de hoy.", ReglasPantallaAsesor.MensajeError(429, "BUSCADOR_ASESOR_TOPE", " Ha llegado a las 20 preguntas de hoy. "));
            Assert.AreEqual("Ha llegado al tope de preguntas por hoy.", ReglasPantallaAsesor.MensajeError(429, null, null));
            Assert.AreEqual("La conversación ha caducado.", ReglasPantallaAsesor.MensajeError(409, null, "La conversación ha caducado."));
        }

        [TestMethod]
        public void Valoracion_SoloLoQueSeHaTocado()
        {
            ValoracionAsesorModel v = ReglasPantallaAsesor.ConstruirValoracion(
                new[] { "1", "2", "3" }, new[] { "1", "2", "3" },
                new[] { new JuicioOpcionModel { Producto = "1", Juicio = JuicioOpcionModel.RECOMENDARIA, Motivo = "no se manda" } },
                null, "  ", false, "tampoco");

            Assert.IsNull(v.ProductosOrden, "Mismo orden que el propuesto: no viaja");
            Assert.AreEqual(1, v.Opciones.Count);
            Assert.IsNull(v.Opciones[0].Motivo, "El motivo solo es de «No encaja»");
            Assert.IsNull(v.FaltaPreguntar);
            Assert.IsNull(v.Comentario, "Sin daño, sin comentario");
            Assert.IsNull(v.ProductosEchaEnFalta);
        }

        [TestMethod]
        public void Valoracion_Completa_ConElJsonDelContrato()
        {
            ValoracionAsesorModel v = ReglasPantallaAsesor.ConstruirValoracion(
                new[] { "40123", "40124", "40125" }, new[] { "40124", "40123", "40125" },
                new[]
                {
                    new JuicioOpcionModel { Producto = "40123", Juicio = JuicioOpcionModel.RECOMENDARIA },
                    new JuicioOpcionModel { Producto = "40124", Juicio = JuicioOpcionModel.NO_ENCAJA, Motivo = "  Lleva perfume " },
                    new JuicioOpcionModel { Producto = "40125", Juicio = null }
                },
                new[] { new KeyValuePair<string, string>(" 39001 ", "Va a pieles atópicas"), new KeyValuePair<string, string>("39001", "repetido") },
                " Si tiene la piel sensible ", true, " Contraindicada en embarazo ");

            JObject json = JObject.Parse(JsonConvert.SerializeObject(v));
            Assert.IsFalse(json.ContainsKey("Nota"), "La nota la deduce la API");
            Assert.AreEqual(true, (bool)json["Daño"]);
            CollectionAssert.AreEqual(new[] { "40124", "40123", "40125" }, json["ProductosOrden"].ToObject<string[]>());
            Assert.AreEqual(2, ((JArray)json["Opciones"]).Count, "La que no se ha juzgado no viaja");
            Assert.AreEqual("NoEncaja", (string)json["Opciones"][1]["Juicio"]);
            Assert.AreEqual("Lleva perfume", (string)json["Opciones"][1]["Motivo"]);
            CollectionAssert.AreEqual(new[] { "39001" }, json["ProductosEchaEnFalta"].ToObject<string[]>());
            Assert.AreEqual("Va a pieles atópicas", (string)json["MotivosEchaEnFalta"]["39001"]);
            Assert.AreEqual("Si tiene la piel sensible", (string)json["FaltaPreguntar"]);
            Assert.AreEqual("Contraindicada en embarazo", (string)json["Comentario"]);
        }

        [TestMethod]
        public void Valoracion_MotivosDeMasDe500SeRecortan()
        {
            ValoracionAsesorModel v = ReglasPantallaAsesor.ConstruirValoracion(null, null, null, null, new string('a', 700), false, null);
            Assert.AreEqual(500, v.FaltaPreguntar.Length);
        }

        [TestMethod]
        public void Mover_EnUnaColeccionObservable()
        {
            var lista = new ObservableCollection<string> { "a", "b", "c" };
            Assert.IsTrue(ReglasPantallaAsesor.Mover(lista, 2, 0));
            CollectionAssert.AreEqual(new[] { "c", "a", "b" }, lista.ToArray());
            Assert.IsFalse(ReglasPantallaAsesor.Mover(lista, 0, 3), "Fuera de la lista no se mueve");
            Assert.IsFalse(ReglasPantallaAsesor.Mover(lista, 1, 1));
            var simple = new List<string> { "a", "b" };
            Assert.IsTrue(ReglasPantallaAsesor.Mover(simple, 0, 1));
            CollectionAssert.AreEqual(new[] { "b", "a" }, simple);
        }

        [TestMethod]
        public void Detalle_ParaDireccion()
        {
            var detalle = new DetalleAsesorModel
            {
                Entendido = JToken.Parse("{\"piel\":\"seca\"}"),
                Candidatos = new List<ProductoAsesorModel> { new ProductoAsesorModel { Producto = "40123", Nombre = "Crema X" } },
                Pasos = new List<PasoDetalleAsesorModel> { new PasoDetalleAsesorModel { Paso = "BUSCAR", Milisegundos = 1234 } },
                Coste = 0.0123m,
                Modelo = "modelo-x"
            };
            string texto = ReglasPantallaAsesor.TextoDetalle(detalle, 6123);
            StringAssert.Contains(texto, "Entendido: {\"piel\":\"seca\"}");
            StringAssert.Contains(texto, "Candidatos (1): 40123 Crema X");
            StringAssert.Contains(texto, "BUSCAR 1.234 ms");
            StringAssert.Contains(texto, "Coste: 0,0123 $ · 6.123 ms · modelo-x");
            Assert.AreEqual(string.Empty, ReglasPantallaAsesor.TextoDetalle(null, 0));
        }

        [TestMethod]
        public void Marcador_ResaltaSuFila_PorEsYoOPorUsuario()
        {
            var vm = new MarcadorAsesorViewModel(new MarcadorAsesorModel
            {
                Yo = new YoMarcadorModel { Usuario = "carlos", Puntos = 46, PuntosSemana = 12, PuestoSemana = 1, Puesto = 3, PreguntasAportadas = 9 },
                Semana = new List<PuestoMarcadorModel>
                {
                    new PuestoMarcadorModel { Puesto = 1, Usuario = "carlos", Nombre = "carlos", Puntos = 12 },
                    new PuestoMarcadorModel { Puesto = 1, Usuario = "laura", Nombre = "laura", Puntos = 12, EsYo = false }
                },
                Total = new List<PuestoMarcadorModel> { new PuestoMarcadorModel { Puesto = 1, Usuario = "alfredo", Nombre = "alfredo", Puntos = 80, EsYo = false } }
            });
            Assert.IsTrue(vm.Semana[0].EsYo, "Sin EsYo de la API, por el usuario");
            Assert.IsFalse(vm.Semana[1].EsYo);
            Assert.AreEqual("1.º", vm.Semana[1].Puesto, "Empate: mismo puesto");
            Assert.AreEqual("46 puntos en total", vm.Resumen);
            Assert.AreEqual("12 puntos esta semana", vm.ResumenSemana);
            Assert.AreEqual("1.º esta semana · 3.º en total", vm.Puestos);
            Assert.AreEqual("Ha colaborado en 9 preguntas.", vm.Colaboracion);

            var sinPuesto = new MarcadorAsesorViewModel(new MarcadorAsesorModel { Yo = new YoMarcadorModel { Usuario = "nuevo" } });
            Assert.AreEqual("Puesto: sin puesto todavía.", sinPuesto.Puestos);
            Assert.IsTrue(sinPuesto.SemanaVacia);
        }
    }
}
