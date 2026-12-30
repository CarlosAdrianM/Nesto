using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.Buscador.Models
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): lo que decide la pantalla, PURO y con pruebas. Las reglas de verdad (puntos, retos, topes)
    /// están en la API; aquí solo los textos y cómo se arma lo que se manda.
    /// </summary>
    public static class ReglasPantallaAsesor
    {
        public const string TIPO_RECOMENDAR = "recomendar";
        public const string TIPO_DUDA = "duda";

        /// <summary>Letras escritas a partir de las cuales se sugieren pantallas y productos.</summary>
        public const int MINIMO_LETRAS = 2;

        public const int MAXIMO_PANTALLAS = 4;
        public const int MAXIMO_PRODUCTOS = 5;
        /// <summary>Los vídeo-protocolos de formación (api/Videos/Buscar), después de los productos.</summary>
        public const int MAXIMO_VIDEOS = 3;

        public const string TEXTO_AYUDA_BARRA = "Busque una pantalla, un producto, un vídeo o haga una pregunta técnica";
        /// <summary>La caja de la pestaña «Asesor» sin conversación abierta (coherente con la barra, 30/12/26).</summary>
        public const string TEXTO_AYUDA_CAJA = "Haga una pregunta técnica…";
        /// <summary>Un tipo de respuesta que esta versión no conoce y que no trae nada que enseñar.</summary>
        public const string TEXTO_SIN_RESPUESTA = "El asesor no ha dado ninguna respuesta. Pruebe a escribir la pregunta de otra forma.";
        public const string TEXTO_SUBTITULO_INICIO = "Pantallas, productos, vídeos y el asesor, en una sola barra";
        public const string TEXTO_EN_PRUEBAS = "En pruebas. Sus correcciones lo mejoran.";
        public const string TEXTO_PENSANDO = "Pensando la respuesta… suele tardar unos segundos";
        public const string TEXTO_NO_DISPONIBLE = "El asesor no está disponible ahora mismo.";
        public const string TEXTO_SIN_CONEXION = "No se ha podido hablar con el servidor. Compruebe la conexión y vuelva a intentarlo.";
        public const string TEXTO_NO_SABEMOS = "No lo sabemos con seguridad.";
        public const string TEXTO_SIN_GUARDAR = "Sin guardar: se volverá a intentar con su siguiente cambio.";
        public const string TEXTO_ORDEN = "Póngalas en el orden en que las recomendaría (arrastrando o con las flechas).";

        private static readonly CultureInfo _es = CultureInfo.GetCultureInfo("es-ES");

        /// <summary>Se sugieren pantallas y productos con 2 letras o más (sin contar espacios de los lados).</summary>
        public static bool HaySugerencias(string texto) => (texto?.Trim().Length ?? 0) >= MINIMO_LETRAS;

        /// <summary>
        /// Carlos 23/12/26: escribir «ban» e Intro abría una pregunta al asesor («ban») en vez de Bancos. Si lo escrito es UNA sola
        /// palabra, sin interrogación, y es el principio del título de una pantalla, lo que se quiere es esa pantalla: sale elegida
        /// ella y no «Preguntar al asesor» (que sigue la primera de la lista, a una flecha). Con dos palabras o más, como siempre.
        /// </summary>
        public static bool EligeLaPantalla(string texto, bool tituloEmpiezaPorLoEscrito)
        {
            string limpio = texto?.Trim() ?? string.Empty;
            return tituloEmpiezaPorLoEscrito && limpio.Length >= MINIMO_LETRAS
                && !limpio.Any(char.IsWhiteSpace) && limpio.IndexOfAny(new[] { '?', '¿' }) < 0;
        }

        /// <summary>La primera fila de las sugerencias: «Preguntar al asesor: "texto"».</summary>
        public static string TextoPreguntar(string texto) => $"Preguntar al asesor: «{texto?.Trim()}»";

        /// <summary>«12 disponibles», «1 disponible», «Sin stock»; vacío si no se sabe.</summary>
        public static string TextoDisponible(int? disponible)
        {
            if (!disponible.HasValue)
            {
                return string.Empty;
            }
            if (disponible.Value <= 0)
            {
                return "Sin stock";
            }
            return disponible.Value == 1 ? "1 disponible" : $"{disponible.Value.ToString("N0", _es)} disponibles";
        }

        public static bool SinStock(int? disponible) => disponible.HasValue && disponible.Value <= 0;

        /// <summary>«24,50 €»; vacío sin precio.</summary>
        public static string TextoPrecio(decimal? precio) => precio.HasValue ? precio.Value.ToString("#,##0.00", _es) + " €" : string.Empty;

        /// <summary>«250 ml», «1,5 l»; vacío si no consta.</summary>
        public static string TextoTamano(decimal? tamano, string unidad)
        {
            if (!tamano.HasValue || tamano.Value <= 0)
            {
                return string.Empty;
            }
            string numero = tamano.Value.ToString("0.##", _es);
            return string.IsNullOrWhiteSpace(unidad) ? numero : numero + " " + unidad.Trim();
        }

        /// <summary>«Ref. 12345 · 250 ml».</summary>
        public static string TextoReferencia(string producto, decimal? tamano, string unidad)
        {
            string referencia = string.IsNullOrWhiteSpace(producto) ? string.Empty : "Ref. " + producto.Trim();
            string medida = TextoTamano(tamano, unidad);
            if (referencia.Length == 0)
            {
                return medida;
            }
            return medida.Length == 0 ? referencia : referencia + " · " + medida;
        }

        /// <summary>«3:25» (minutos y segundos), «1:02:05» pasada la hora; vacío sin momento o negativo.</summary>
        public static string TextoMinuto(int? segundos)
        {
            if (!segundos.HasValue || segundos.Value < 0)
            {
                return string.Empty;
            }
            var tiempo = TimeSpan.FromSeconds(segundos.Value);
            return tiempo.TotalHours >= 1
                ? $"{(int)tiempo.TotalHours}:{tiempo.Minutes:00}:{tiempo.Seconds:00}"
                : $"{(int)tiempo.TotalMinutes}:{tiempo.Seconds:00}";
        }

        /// <summary>
        /// El detalle de un vídeo en la barra: «Protocolo» si lo es, la fecha y «aparece {producto} en el minuto m:ss» si la búsqueda
        /// casa con un producto del vídeo. «Protocolo · 12/11/2026 · aparece Crema X en el minuto 3:25».
        /// </summary>
        public static string TextoDetalleVideo(VideoAsesorModel video)
        {
            if (video == null)
            {
                return string.Empty;
            }
            var partes = new List<string>();
            if (video.EsUnProtocolo)
            {
                partes.Add("Protocolo");
            }
            if (video.FechaPublicacion > DateTime.MinValue)
            {
                partes.Add(video.FechaPublicacion.ToString("dd/MM/yyyy", _es));
            }
            string minuto = TextoMinuto(video.TiempoAparicion);
            if (minuto.Length > 0)
            {
                string producto = video.ProductoCoincidente?.Trim();
                partes.Add(string.IsNullOrEmpty(producto) ? $"en el minuto {minuto}" : $"aparece {producto} en el minuto {minuto}");
            }
            return string.Join(" · ", partes);
        }

        /// <summary>El enlace para ver el vídeo: en el momento del producto si lo hay; si no, el del vídeo; null sin ninguno.</summary>
        public static string EnlaceVideo(VideoAsesorModel video)
        {
            if (video == null)
            {
                return null;
            }
            if (!string.IsNullOrWhiteSpace(video.UrlVideoEnMomento))
            {
                return video.UrlVideoEnMomento.Trim();
            }
            return string.IsNullOrWhiteSpace(video.UrlVideo) ? null : video.UrlVideo.Trim();
        }

        /// <summary>«No lo sabemos con seguridad» cuando la respuesta a una duda es «parte» o «no».</summary>
        public static bool NoLoSabemos(string sabe)
        {
            string valor = sabe?.Trim().ToLowerInvariant();
            return valor == "parte" || valor == "no";
        }

        /// <summary>
        /// Un tipo que no es ni recomendar ni duda (30/12/26: lo escrito no es una pregunta, p. ej. solo una referencia). Se enseñan el
        /// aviso y lo que traiga, sin juego. Sin tipo (respuestas antiguas) es recomendar, como siempre.
        /// </summary>
        public static bool EsTipoDesconocido(string tipo) => !string.IsNullOrWhiteSpace(tipo) && !EsDuda(tipo)
            && !string.Equals(tipo.Trim(), TIPO_RECOMENDAR, StringComparison.OrdinalIgnoreCase);

        public static bool EsDuda(string tipo) => string.Equals(tipo?.Trim(), TIPO_DUDA, StringComparison.OrdinalIgnoreCase);

        /// <summary>«3.º»; vacío sin puesto.</summary>
        public const string TEXTO_SIN_PUESTO = "sin puesto todavía";

        public static string TextoPuesto(int? puesto) => puesto.HasValue && puesto.Value > 0 ? $"{puesto.Value}.º" : string.Empty;

        /// <summary>«1 punto», «34 puntos».</summary>
        public static string TextoPuntos(int puntos) => puntos == 1 ? "1 punto" : $"{puntos.ToString("N0", _es)} puntos";

        /// <summary>La línea de la pantalla principal y de la cabecera: «34 puntos · 3.º esta semana».</summary>
        public static string TextoMarcadorCorto(int total, int? puestoSemana)
        {
            // Puesto null = sin puntos esta semana o cuenta de prueba (CAMBIOS_CONTRATO, punto 4)
            string puesto = TextoPuesto(puestoSemana);
            return puesto.Length == 0 ? $"{TextoPuntos(total)} · {TEXTO_SIN_PUESTO}" : $"{TextoPuntos(total)} · {puesto} esta semana";
        }

        /// <summary>«Ha colaborado en 1 pregunta» / «en N preguntas».</summary>
        public static string TextoColaboracion(int preguntas)
            => preguntas == 1 ? "Ha colaborado en 1 pregunta." : $"Ha colaborado en {preguntas.ToString("N0", _es)} preguntas.";

        /// <summary>«+2» para animar junto al gesto; vacío si no se ha ganado nada (nunca se anuncia una bajada).</summary>
        public static string TextoGanados(int ganados) => ganados > 0 ? "+" + ganados.ToString(_es) : string.Empty;

        /// <summary>«Reto de hoy · ya lo han valorado 3 compañeros».</summary>
        public static string TextoValoradoPor(int valoradoPor)
            => valoradoPor <= 0 ? "Nadie lo ha valorado todavía" : valoradoPor == 1 ? "Lo ha valorado 1 compañero" : $"Lo han valorado {valoradoPor} compañeros";

        /// <summary>
        /// El mensaje para el usuario de un error de la API: 429 (topes) y 409 (conversación caducada) con el texto de la API; 503 «no
        /// está disponible»; sin conexión, el de la conexión; el resto, el texto de la API o uno genérico.
        /// </summary>
        public static string MensajeError(int estado, string codigo, string mensajeApi)
        {
            bool hayTexto = !string.IsNullOrWhiteSpace(mensajeApi);
            switch (estado)
            {
                case 0:
                    return TEXTO_SIN_CONEXION;
                case 503:
                    return TEXTO_NO_DISPONIBLE;
                case 429:
                    return hayTexto ? mensajeApi.Trim() : "Ha llegado al tope de preguntas por hoy.";
                case 409:
                    return hayTexto ? mensajeApi.Trim() : "Esta conversación ya no se puede seguir. Empiece una nueva pregunta.";
                case 403:
                    return hayTexto ? mensajeApi.Trim() : "No tiene permiso para usar el asesor.";
                default:
                    return hayTexto ? mensajeApi.Trim() : $"El asesor ha devuelto un error ({estado}). Vuelva a intentarlo.";
            }
        }

        /// <summary>
        /// La valoración COMPLETA de un mensaje a partir de lo que ha hecho el usuario en la pantalla. Solo viaja lo que se ha tocado:
        /// el orden solo si es distinto del propuesto, los textos sin espacios de los lados y los vacíos fuera.
        /// </summary>
        public static ValoracionAsesorModel ConstruirValoracion(
            IEnumerable<string> ordenPropuesto,
            IEnumerable<string> ordenActual,
            IEnumerable<JuicioOpcionModel> juicios,
            IEnumerable<KeyValuePair<string, string>> echaEnFalta,
            string faltaPreguntar,
            bool dano,
            string motivoDano)
        {
            var valoracion = new ValoracionAsesorModel { Dano = dano };

            List<string> propuesto = (ordenPropuesto ?? Enumerable.Empty<string>()).Select(Limpio).ToList();
            List<string> actual = (ordenActual ?? Enumerable.Empty<string>()).Select(Limpio).ToList();
            if (actual.Count > 1 && !actual.SequenceEqual(propuesto, StringComparer.OrdinalIgnoreCase))
            {
                valoracion.ProductosOrden = actual;
            }

            List<JuicioOpcionModel> juzgadas = (juicios ?? Enumerable.Empty<JuicioOpcionModel>())
                .Where(j => j != null && !string.IsNullOrWhiteSpace(j.Producto) && !string.IsNullOrWhiteSpace(j.Juicio))
                .Select(j => new JuicioOpcionModel
                {
                    Producto = Limpio(j.Producto),
                    Juicio = j.Juicio,
                    Motivo = j.Juicio == JuicioOpcionModel.NO_ENCAJA ? Recortar(VacioANull(j.Motivo), 500) : null
                })
                .ToList();
            if (juzgadas.Count > 0)
            {
                valoracion.Opciones = juzgadas;
            }

            var faltan = new List<string>();
            var motivos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> falta in echaEnFalta ?? Enumerable.Empty<KeyValuePair<string, string>>())
            {
                string producto = Limpio(falta.Key);
                if (producto.Length == 0 || faltan.Contains(producto, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }
                faltan.Add(producto);
                string motivo = Recortar(VacioANull(falta.Value), 500);
                if (motivo != null)
                {
                    motivos[producto] = motivo;
                }
            }
            if (faltan.Count > 0)
            {
                valoracion.ProductosEchaEnFalta = faltan;
            }
            if (motivos.Count > 0)
            {
                valoracion.MotivosEchaEnFalta = motivos;
            }

            valoracion.FaltaPreguntar = Recortar(VacioANull(faltaPreguntar), 500);
            valoracion.Comentario = dano ? Recortar(VacioANull(motivoDano), 1000) : null;
            return valoracion;
        }

        /// <summary>Si la valoración no lleva nada (no se manda: no hay gesto que guardar).</summary>
        public static bool EstaVacia(ValoracionAsesorModel valoracion)
            => valoracion == null || (!valoracion.Dano && valoracion.ProductosOrden == null && valoracion.Opciones == null
                && valoracion.ProductosEchaEnFalta == null && valoracion.FaltaPreguntar == null && valoracion.Comentario == null);

        /// <summary>Mueve el elemento de <paramref name="desde"/> a <paramref name="hasta"/> (para el orden de las tarjetas).</summary>
        public static bool Mover<T>(IList<T> lista, int desde, int hasta)
        {
            if (lista == null || desde < 0 || desde >= lista.Count || hasta < 0 || hasta >= lista.Count || desde == hasta)
            {
                return false;
            }
            if (lista is System.Collections.ObjectModel.ObservableCollection<T> observable)
            {
                observable.Move(desde, hasta); // la vista mueve la tarjeta sin volver a crearla
                return true;
            }
            T elemento = lista[desde];
            lista.RemoveAt(desde);
            lista.Insert(hasta, elemento);
            return true;
        }

        /// <summary>
        /// El desplegable «Detalle» (solo Dirección e Informática): lo entendido, los candidatos, los pasos con su tiempo y el coste.
        /// </summary>
        public static string TextoDetalle(DetalleAsesorModel detalle, long milisegundos)
        {
            if (detalle == null)
            {
                return string.Empty;
            }
            var lineas = new List<string>();
            if (detalle.Entendido != null && detalle.Entendido.Type != Newtonsoft.Json.Linq.JTokenType.Null)
            {
                lineas.Add("Entendido: " + detalle.Entendido.ToString(Newtonsoft.Json.Formatting.None));
            }
            if (detalle.Clase != null && detalle.Clase.Type != Newtonsoft.Json.Linq.JTokenType.Null)
            {
                lineas.Add("Clase: " + detalle.Clase.ToString(Newtonsoft.Json.Formatting.None));
            }
            if (detalle.Sin != null && detalle.Sin.Count > 0)
            {
                lineas.Add($"Sin: {string.Join(", ", detalle.Sin)} ({detalle.Quitados} productos quitados)");
            }
            if (!string.IsNullOrWhiteSpace(detalle.Corte))
            {
                lineas.Add("Corte: " + detalle.Corte.Trim());
            }
            if (detalle.Candidatos != null && detalle.Candidatos.Count > 0)
            {
                lineas.Add($"Candidatos ({detalle.Candidatos.Count}): " + string.Join(", ",
                    detalle.Candidatos.Where(c => c != null).Select(c => $"{c.Producto?.Trim()} {c.Nombre?.Trim()}".Trim())));
            }
            if (detalle.CriteriosUsados != null && detalle.CriteriosUsados.Count > 0)
            {
                lineas.Add($"Criterios ({detalle.CriteriosUsados.Count}): " + string.Join(", ", detalle.CriteriosUsados));
            }
            if (!string.IsNullOrWhiteSpace(detalle.Cita))
            {
                lineas.Add("Cita: " + detalle.Cita.Trim());
            }
            if (detalle.Pasos != null && detalle.Pasos.Count > 0)
            {
                lineas.Add("Pasos: " + string.Join(" · ", detalle.Pasos.Where(p => p != null)
                    .Select(p => $"{p.Paso} {p.Milisegundos.ToString("N0", _es)} ms")));
            }
            string coste = detalle.Coste.ToString("0.0000", _es) + " $";
            string modelo = string.IsNullOrWhiteSpace(detalle.Modelo) ? string.Empty : " · " + detalle.Modelo.Trim();
            string textos = string.IsNullOrWhiteSpace(detalle.VersionesTextos) ? string.Empty : " · textos " + detalle.VersionesTextos.Trim();
            lineas.Add($"Coste: {coste} · {milisegundos.ToString("N0", _es)} ms{modelo}{textos}");
            return string.Join(Environment.NewLine, lineas);
        }

        private static string Limpio(string texto) => texto?.Trim() ?? string.Empty;

        private static string VacioANull(string texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        private static string Recortar(string texto, int maximo) => texto == null || texto.Length <= maximo ? texto : texto.Substring(0, maximo);
    }
}
