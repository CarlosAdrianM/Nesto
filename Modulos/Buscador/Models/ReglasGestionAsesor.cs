using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.Buscador.Models
{
    /// <summary>
    /// Asesor · Gestión y la carta «Validar una propuesta» (Carlos 18/12/26): lo que decide la pantalla, PURO y con pruebas. Las reglas
    /// de verdad (cuándo se acepta una propuesta, puntos, directora técnica) están en la API (ReglaVotacionCriterio); aquí solo los
    /// textos y cómo se arma lo que se manda.
    /// </summary>
    public static class ReglasGestionAsesor
    {
        public const string TEXTO_SIN_TABLAS = "La gestión del asesor todavía no está preparada en el servidor (faltan sus tablas). "
            + "El asesor y el juego siguen funcionando; esta parte se activará cuando se lance su script.";
        public const string TEXTO_SIN_TEXTO_CRITERIO = "No se puede volver a redactar: falta cargar en el servidor el texto de instrucciones "
            + "«CRITERIO». Puede corregir el texto a mano y guardarlo.";
        public const string TEXTO_YA_DECIDIDA = "Esta propuesta ya se ha decidido mientras la miraba.";
        public const string TEXTO_SIN_REDACTAR = "Esta propuesta todavía no tiene texto. Pulse «Volver a redactar» o escriba el criterio a mano antes de aceptarla.";
        public const string TEXTO_YA_ES_ASI = "La propuesta ya está así: no hay nada que forzar.";
        public const string TEXTO_IA_NO_DISPONIBLE = "El modelo no ha podido redactar ahora mismo. Vuelva a intentarlo en un rato o escriba el criterio a mano.";
        public const string TEXTO_SIN_PERMISO = "Esta pantalla es solo para Dirección e Informática.";
        public const string TEXTO_SIN_VALIDACIONES = "Ahora mismo no hay afirmaciones por validar. ¡Gracias por su ayuda!";
        /// <summary>La pregunta de la carta: NEUTRA (Carlos 13:45: si se dice que lo ha dicho un compañero, se tiende a darle la razón).</summary>
        // Carlos 21/12/26 (novedad 1737): el primer votante dijo «No» a dos frases correctas porque juzgó la RESPUESTA del asesor que se
        // enseña al lado, no la frase. La pregunta dice ahora QUÉ se vota y para qué sirve; sigue neutra (no dice quién la propone).
        public const string TEXTO_PREGUNTA_VALIDAR = "¿Es correcta esta frase? Si se aprueba, el asesor la seguirá como norma.";
        // Carlos 22/12/26 (incidencia 1757): con la pregunta y la respuesta del asesor a la vista se creía que se votaba la respuesta. La
        // carta enseña SOLO la frase que se vota; lo demás, plegado detrás de «Ver de dónde sale» y diciendo que no se vota.
        /// <summary>La cabecera del recuadro de la frase en la carta «Validar».</summary>
        public const string TEXTO_CABECERA_FRASE_VALIDAR = "LA FRASE QUE SE VOTA";
        /// <summary>Debajo de la frase, en el recuadro: para qué sirve.</summary>
        public const string TEXTO_NORMA_VALIDAR = "Si se aprueba, el asesor la seguirá como norma.";
        /// <summary>La pregunta de la carta «Validar», encima de los botones: neutra.</summary>
        public const string TEXTO_ACUERDO_VALIDAR = "¿Está de acuerdo con esta afirmación?";
        /// <summary>El desplegable con la pregunta original y lo que respondió el asesor.</summary>
        public const string TEXTO_VER_DE_DONDE_SALE = "Ver de dónde sale";
        /// <summary>Dentro del desplegable.</summary>
        public const string TEXTO_CONTEXTO_NO_SE_VOTA = "Solo para situarse: esto NO se vota. Es la pregunta que se le hizo al asesor y lo que contestó; la frase de arriba salió de ahí.";

        private static readonly CultureInfo _es = CultureInfo.GetCultureInfo("es-ES");

        #region Errores

        /// <summary>
        /// El mensaje de un error de la gestión: sin tablas, sin el texto CRITERIO, propuesta ya decidida y 403 con su frase propia;
        /// el resto, el de siempre del asesor.
        /// </summary>
        public static string MensajeError(int estado, string codigo, string mensajeApi)
        {
            switch (codigo)
            {
                case Services.AsesorApiException.CODIGO_GESTION_SIN_TABLAS:
                    return TEXTO_SIN_TABLAS;
                case Services.AsesorApiException.CODIGO_SIN_TEXTO_CRITERIO:
                    return TEXTO_SIN_TEXTO_CRITERIO;
                case Services.AsesorApiException.CODIGO_PROPUESTA_DECIDIDA:
                    return string.IsNullOrWhiteSpace(mensajeApi) ? TEXTO_YA_DECIDIDA : mensajeApi.Trim();
                case Services.AsesorApiException.CODIGO_PROPUESTA_SIN_REDACTAR:
                    return string.IsNullOrWhiteSpace(mensajeApi) ? TEXTO_SIN_REDACTAR : mensajeApi.Trim();
                case Services.AsesorApiException.CODIGO_PROPUESTA_YA_DECIDIDA_ASI:
                    return string.IsNullOrWhiteSpace(mensajeApi) ? TEXTO_YA_ES_ASI : mensajeApi.Trim();
                case Services.AsesorApiException.CODIGO_IA_NO_DISPONIBLE:
                    return TEXTO_IA_NO_DISPONIBLE;
            }
            if (estado == 403)
            {
                return string.IsNullOrWhiteSpace(mensajeApi) ? TEXTO_SIN_PERMISO : mensajeApi.Trim();
            }
            if (estado == 503)
            {
                return string.IsNullOrWhiteSpace(mensajeApi) ? ReglasPantallaAsesor.TEXTO_NO_DISPONIBLE : mensajeApi.Trim();
            }
            return ReglasPantallaAsesor.MensajeError(estado, codigo, mensajeApi);
        }

        public static string MensajeError(Services.AsesorApiException ex)
            => ex == null ? string.Empty : MensajeError(ex.Estado, ex.Codigo, ex.MensajeApi);

        #endregion

        #region Propuestas

        /// <summary>«Sin redactar», «En votación», «Aceptada», «Rechazada».</summary>
        public static string TextoEstado(string estado)
        {
            switch (estado?.Trim())
            {
                case EstadosPropuesta.SIN_REDACTAR: return "Sin redactar";
                case EstadosPropuesta.EN_VOTACION: return "En votación";
                case EstadosPropuesta.ACEPTADA: return "Aceptada";
                case EstadosPropuesta.RECHAZADA: return "Rechazada";
                default: return estado?.Trim() ?? string.Empty;
            }
        }

        /// <summary>«por votos», «por la directora técnica (usuario1)», «forzada por usuario3».</summary>
        public static string TextoDecididaPor(string decididaPor)
        {
            string valor = decididaPor?.Trim();
            if (string.IsNullOrEmpty(valor))
            {
                return string.Empty;
            }
            int dos = valor.IndexOf(':');
            string tipo = dos >= 0 ? valor.Substring(0, dos) : valor;
            string quien = dos >= 0 ? valor.Substring(dos + 1).Trim() : string.Empty;
            switch (tipo)
            {
                case "Votos": return "por votos";
                case "DirectoraTecnica": return quien.Length > 0 ? $"por la directora técnica ({quien})" : "por la directora técnica";
                case "Gestion": return quien.Length > 0 ? $"forzada por {quien}" : "forzada desde la gestión";
                default: return valor;
            }
        }

        /// <summary>«Le falta 1 sí para aceptarse sola», «Solo la decide la directora técnica»; vacío si ya está decidida.</summary>
        public static string TextoFaltan(int? faltan, bool soloDirectoraTecnica, string estado)
        {
            if (estado != EstadosPropuesta.EN_VOTACION)
            {
                return string.Empty;
            }
            if (soloDirectoraTecnica)
            {
                return "Toca la seguridad: solo la decide la directora técnica";
            }
            if (!faltan.HasValue)
            {
                return string.Empty;
            }
            return faltan.Value <= 0 ? "A punto de decidirse" : faltan.Value == 1 ? "Le falta 1 sí para aceptarse sola" : $"Le faltan {faltan.Value} síes para aceptarse sola";
        }

        /// <summary>«Sí», «No», «No lo sé».</summary>
        public static string TextoVoto(string voto)
        {
            switch (voto?.Trim())
            {
                case VotosValidacion.SI: return "Sí";
                case VotosValidacion.NO: return "No";
                case VotosValidacion.NO_SE: return "No lo sé";
                default: return voto?.Trim() ?? string.Empty;
            }
        }

        /// <summary>«Echa en falta», «No encaja»…</summary>
        public static string TextoTipoAportacion(string tipo)
        {
            switch (tipo?.Trim())
            {
                case "EchaEnFalta": return "Echa en falta";
                case "NoEncaja": return "No encaja";
                case "Recomendaria": return "La recomendaría";
                case "FaltaPreguntar": return "Faltaba preguntar";
                case "Dano": return "Puede hacer daño";
                case "Orden": return "Otro orden";
                default: return tipo?.Trim() ?? string.Empty;
            }
        }

        /// <summary>
        /// «Fiable: 6 de 7 de control» / «NO CUENTA: 2 de 6 de control» / vacío sin datos (menos de 5 contestadas). Solo supervisión.
        /// </summary>
        public static string TextoFiabilidad(int contestadas, int aciertos, bool cuenta)
        {
            if (contestadas <= 0)
            {
                return string.Empty;
            }
            string base_ = $"{aciertos} de {contestadas} de control";
            return cuenta ? "Fiable: " + base_ : "NO CUENTA: " + base_;
        }

        /// <summary>«3 sí · 1 no · 1 no lo sabe».</summary>
        public static string TextoRecuento(int si, int no, int noSe = 0)
        {
            string texto = $"{si.ToString(_es)} sí · {no.ToString(_es)} no";
            return noSe > 0 ? texto + (noSe == 1 ? " · 1 no lo sabe" : $" · {noSe.ToString(_es)} no lo saben") : texto;
        }

        /// <summary>«Recomendar» / «Evitar».</summary>
        public static string TextoSentido(string sentido)
            => string.Equals(sentido?.Trim(), SentidosCriterio.EVITAR, StringComparison.OrdinalIgnoreCase) ? "Evitar" : "Recomendar";

        public static bool EsEvitar(string sentido) => string.Equals(sentido?.Trim(), SentidosCriterio.EVITAR, StringComparison.OrdinalIgnoreCase);

        /// <summary>«Crema A (Ref. 40123)»; sin nombre, «Ref. 40123».</summary>
        public static string TextoProducto(ProductoCriterioModel producto)
        {
            if (producto == null)
            {
                return string.Empty;
            }
            string referencia = string.IsNullOrWhiteSpace(producto.Producto) ? string.Empty : "Ref. " + producto.Producto.Trim();
            if (string.IsNullOrWhiteSpace(producto.Nombre))
            {
                return referencia;
            }
            return referencia.Length == 0 ? producto.Nombre.Trim() : $"{producto.Nombre.Trim()} ({referencia})";
        }

        /// <summary>Los productos de un criterio en una línea: «Recomendar: A, B · Evitar: C».</summary>
        public static string TextoProductos(IEnumerable<ProductoCriterioModel> productos)
        {
            List<ProductoCriterioModel> lista = (productos ?? Enumerable.Empty<ProductoCriterioModel>()).Where(p => p != null).ToList();
            var partes = new List<string>();
            List<string> recomendar = lista.Where(p => !EsEvitar(p.Sentido)).Select(TextoProducto).Where(t => t.Length > 0).ToList();
            List<string> evitar = lista.Where(p => EsEvitar(p.Sentido)).Select(TextoProducto).Where(t => t.Length > 0).ToList();
            if (recomendar.Count > 0)
            {
                partes.Add("Recomendar: " + string.Join(", ", recomendar));
            }
            if (evitar.Count > 0)
            {
                partes.Add("Evitar: " + string.Join(", ", evitar));
            }
            return string.Join(" · ", partes);
        }

        /// <summary>
        /// El criterio que se manda al corregir o forzar: textos sin espacios de los lados, productos sin repetir ni vacíos y con el
        /// sentido normalizado. Null si no hay texto (no se puede guardar un criterio vacío).
        /// </summary>
        public static CriterioNuevoModel CriterioParaGuardar(string pregunta, string texto, IEnumerable<ProductoCriterioModel> productos, bool seguridad)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return null;
            }
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lista = new List<ProductoCriterioModel>();
            foreach (ProductoCriterioModel producto in productos ?? Enumerable.Empty<ProductoCriterioModel>())
            {
                string referencia = producto?.Producto?.Trim();
                if (string.IsNullOrEmpty(referencia) || !vistos.Add(referencia))
                {
                    continue;
                }
                lista.Add(new ProductoCriterioModel
                {
                    Producto = referencia,
                    Nombre = string.IsNullOrWhiteSpace(producto.Nombre) ? null : producto.Nombre.Trim(),
                    Sentido = EsEvitar(producto.Sentido) ? SentidosCriterio.EVITAR : SentidosCriterio.RECOMENDAR
                });
            }
            return new CriterioNuevoModel
            {
                Pregunta = string.IsNullOrWhiteSpace(pregunta) ? null : pregunta.Trim(),
                Texto = texto.Trim(),
                Productos = lista,
                Seguridad = seguridad
            };
        }

        /// <summary>
        /// Lo que dice el resultado de forzar: «Ensayo: se aceptaría como J12 y se darían 50 puntos a usuario1 y usuario2.» o, de verdad,
        /// «Aceptada como J12. 50 puntos a usuario1 y usuario2.» (más «El criterio entrará en la búsqueda en cuanto se calcule su vector.»).
        /// </summary>
        public static string TextoResultadoForzar(RespuestaForzarModel respuesta, bool aceptar, bool ensayo)
        {
            if (respuesta == null)
            {
                return string.Empty;
            }
            var lineas = new List<string>();
            string puntos = TextoPuntosDados(respuesta.PuntosDados);
            if (!aceptar)
            {
                lineas.Add(ensayo ? "Ensayo: se rechazaría (sin quitar puntos a nadie)." : "Rechazada. No se quitan puntos a nadie.");
            }
            else
            {
                string clave = string.IsNullOrWhiteSpace(respuesta.CriterioClave) ? string.Empty : " como " + respuesta.CriterioClave.Trim();
                lineas.Add(ensayo
                    ? $"Ensayo: se aceptaría{clave}" + (puntos.Length > 0 ? $" y se darían {puntos}." : ".")
                    : $"Aceptada{clave}." + (puntos.Length > 0 ? $" {Mayuscula(puntos)}." : string.Empty));
                if (!ensayo && !respuesta.VectorCalculado)
                {
                    lineas.Add("El criterio entrará en la búsqueda en cuanto se calcule su vector (se reintenta solo).");
                }
            }
            foreach (string aviso in (respuesta.Avisos ?? new List<string>())
                .Where(a => !string.IsNullOrWhiteSpace(a) && !(ensayo && a.TrimStart().StartsWith("Ensayo", StringComparison.OrdinalIgnoreCase))))
            {
                lineas.Add(aviso.Trim());
            }
            return string.Join(Environment.NewLine, lineas);
        }

        /// <summary>«50 puntos a usuario1 y usuario2».</summary>
        public static string TextoPuntosDados(IEnumerable<PuntosDadosModel> puntos)
        {
            List<PuntosDadosModel> lista = (puntos ?? Enumerable.Empty<PuntosDadosModel>()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.Usuario)).ToList();
            if (lista.Count == 0)
            {
                return string.Empty;
            }
            return string.Join("; ", lista.GroupBy(p => p.Puntos)
                .Select(g => $"{ReglasPantallaAsesor.TextoPuntos(g.Key)} a {Enumerar(g.Select(p => p.Usuario.Trim()))}"));
        }

        #endregion

        /// <summary>
        /// Una respuesta del asesor en líneas para «Antes y después»: cada opción «Nombre (Ref. X): por qué», con la pregunta clave
        /// delante si la hay; una duda, su texto; un aviso, al final.
        /// </summary>
        public static List<string> LineasRespuesta(RespuestaAsesorModel respuesta)
        {
            var lineas = new List<string>();
            if (respuesta == null)
            {
                lineas.Add("(sin respuesta)");
                return lineas;
            }
            if (ReglasPantallaAsesor.EsDuda(respuesta.Tipo) && !string.IsNullOrWhiteSpace(respuesta.Respuesta))
            {
                lineas.Add(respuesta.Respuesta.Trim());
            }
            if (!string.IsNullOrWhiteSpace(respuesta.PreguntaClave))
            {
                lineas.Add("Pregunta antes: " + respuesta.PreguntaClave.Trim());
            }
            int n = 1;
            foreach (ProductoAsesorModel opcion in (respuesta.Opciones ?? new List<ProductoAsesorModel>()).Where(o => o != null))
            {
                string nombre = TextoProducto(new ProductoCriterioModel { Producto = opcion.Producto, Nombre = opcion.Nombre });
                lineas.Add(string.IsNullOrWhiteSpace(opcion.PorQue) ? $"{n}. {nombre}" : $"{n}. {nombre}: {opcion.PorQue.Trim()}");
                n++;
            }
            if (!string.IsNullOrWhiteSpace(respuesta.Aviso))
            {
                lineas.Add("Aviso: " + respuesta.Aviso.Trim());
            }
            if (lineas.Count == 0)
            {
                lineas.Add("(sin productos)");
            }
            return lineas;
        }

        /// <summary>«La respuesta cambia.» / «La respuesta es la misma: el criterio no la ha cambiado.»</summary>
        public static string TextoCambia(bool cambia)
            => cambia ? "La respuesta cambia." : "La respuesta es la misma: el criterio todavía no la cambia.";

        #region Carta «Validar una propuesta»

        /// <summary>«Hay 1 afirmación por validar» / «Hay N afirmaciones por validar»; vacío con 0 o null.</summary>
        public static string TextoValidacionesPendientes(int? cuantas)
        {
            if (!cuantas.HasValue || cuantas.Value <= 0)
            {
                return string.Empty;
            }
            return cuantas.Value == 1
                ? "Hay 1 afirmación por validar"
                : $"Hay {cuantas.Value.ToString("N0", _es)} afirmaciones por validar";
        }

        /// <summary>
        /// Lo que se dice tras votar. NUNCA cuántos han votado ni qué (Carlos 13:45): solo si con su voto se ha decidido. No se usa el
        /// texto de la API para no colar recuentos.
        /// </summary>
        public static string TextoTrasVotar(RespuestaVotoModel respuesta)
        {
            switch (respuesta?.Estado?.Trim())
            {
                case EstadosPropuesta.ACEPTADA:
                    return "¡Gracias! Con su voto, la afirmación ya forma parte del asesor.";
                case EstadosPropuesta.RECHAZADA:
                    return "¡Gracias! Con su voto, la afirmación se ha descartado.";
                default:
                    return "¡Gracias! Su voto se ha guardado.";
            }
        }

        /// <summary>El voto que se manda: el motivo sin espacios de los lados, 500 como mucho, y vacío fuera.</summary>
        public static VotoValidacionModel ConstruirVoto(string voto, string motivo)
        {
            string limpio = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
            if (limpio != null && limpio.Length > 500)
            {
                limpio = limpio.Substring(0, 500);
            }
            return new VotoValidacionModel { Voto = voto, Motivo = limpio };
        }

        #endregion

        #region Resumen y puntos

        /// <summary>La cabecera: «Hoy 12 preguntas · 85 esta semana · 140 valoraciones · 9 participantes».</summary>
        public static string TextoActividad(ResumenGestionModel r)
            => r == null ? string.Empty
               : $"Hoy {Cuenta(r.PreguntasHoy, "pregunta", "preguntas")} · esta semana {Cuenta(r.PreguntasSemana, "pregunta", "preguntas")}, "
                 + $"{Cuenta(r.Valoraciones, "valoración", "valoraciones")}, {Cuenta(r.VotosSemana, "voto", "votos")} y "
                 + $"{Cuenta(r.Participantes, "participante", "participantes")}";

        /// <summary>«6 en votación (2 de seguridad) · 1 sin redactar · 3 aceptadas solas y 1 rechazada esta semana · 14 criterios del juego».</summary>
        public static string TextoPropuestas(ResumenGestionModel r)
        {
            if (r == null)
            {
                return string.Empty;
            }
            var partes = new List<string>();
            string votacion = $"{r.PropuestasEnVotacion.ToString("N0", _es)} en votación";
            if (r.Seguridad > 0)
            {
                votacion += $" ({r.Seguridad.ToString("N0", _es)} de seguridad)";
            }
            partes.Add(votacion);
            if (r.SinRedactar > 0)
            {
                partes.Add($"{r.SinRedactar.ToString("N0", _es)} sin redactar");
            }
            string aceptadas = r.AceptadasSolasSemana == 1 ? "1 aceptada sola" : $"{r.AceptadasSolasSemana.ToString("N0", _es)} aceptadas solas";
            string rechazadas = r.RechazadasSemana == 1 ? "1 rechazada" : $"{r.RechazadasSemana.ToString("N0", _es)} rechazadas";
            partes.Add($"{aceptadas} y {rechazadas} esta semana");
            partes.Add(Cuenta(r.CriteriosDelJuego, "criterio del juego", "criterios del juego"));
            return string.Join(" · ", partes);
        }

        /// <summary>«Gasto: 0,42 $ hoy · 8,10 $ este mes».</summary>
        public static string TextoGasto(ResumenGestionModel r)
            => r == null ? string.Empty : $"Gasto: {r.GastoHoyUsd.ToString("0.00", _es)} $ hoy · {r.GastoMesUsd.ToString("0.00", _es)} $ este mes";

        /// <summary>
        /// Los puntos a mano: usuario, puntos (entero distinto de 0, ±1.000 como mucho) y motivo obligatorios. Devuelve el motivo por el
        /// que no se puede mandar (null si se puede).
        /// </summary>
        public static string FaltaEnPuntosAMano(string usuario, string puntos, string motivo, out int valor)
        {
            valor = 0;
            if (string.IsNullOrWhiteSpace(usuario))
            {
                return "Elija a quién.";
            }
            if (!int.TryParse(puntos?.Trim(), NumberStyles.AllowLeadingSign, _es, out valor) || valor == 0)
            {
                return "Escriba los puntos (un número entero, en negativo para quitar).";
            }
            if (Math.Abs(valor) > 1000)
            {
                return "Como mucho 1.000 puntos de una vez.";
            }
            if (string.IsNullOrWhiteSpace(motivo))
            {
                return "Escriba el motivo.";
            }
            return null;
        }

        /// <summary>Lo que dice el ensayo o el apunte: «Ensayo: usuario1 pasaría de 46 a 96 puntos.»</summary>
        public static string TextoResultadoPuntos(RespuestaPuntosAManoModel r)
        {
            if (r == null)
            {
                return string.Empty;
            }
            string quien = string.IsNullOrWhiteSpace(r.Nombre) ? r.Usuario?.Trim() : r.Nombre.Trim();
            return r.Ensayo
                ? $"Ensayo: {quien} pasaría de {r.TotalAntes.ToString("N0", _es)} a {r.TotalDespues.ToString("N0", _es)} puntos. Pulse «Apuntar» para hacerlo."
                : $"Hecho: {quien} tiene ahora {ReglasPantallaAsesor.TextoPuntos(r.TotalDespues)} (antes {r.TotalAntes.ToString("N0", _es)}).";
        }

        /// <summary>Retos: «Apto (a mano)», «No apto (a mano)», «Apto según la regla», «No apto según la regla».</summary>
        public static string TextoDecisionReto(bool? apto, bool aptoPorRegla)
            => apto.HasValue ? (apto.Value ? "Apto (a mano)" : "No apto (a mano)") : (aptoPorRegla ? "Apto según la regla" : "No apto según la regla");

        /// <summary>El reto se usa al final: lo que se decidió a mano o, si no, la regla.</summary>
        public static bool EsAptoFinal(bool? apto, bool aptoPorRegla) => apto ?? aptoPorRegla;

        #endregion

        private static string Cuenta(int n, string singular, string plural) => n == 1 ? "1 " + singular : $"{n.ToString("N0", _es)} {plural}";

        private static string Mayuscula(string texto) => string.IsNullOrEmpty(texto) ? texto : char.ToUpper(texto[0], _es) + texto.Substring(1);

        /// <summary>«a», «a y b», «a, b y c».</summary>
        public static string Enumerar(IEnumerable<string> elementos)
        {
            List<string> lista = (elementos ?? Enumerable.Empty<string>()).Where(e => !string.IsNullOrWhiteSpace(e)).ToList();
            if (lista.Count <= 1)
            {
                return lista.FirstOrDefault() ?? string.Empty;
            }
            return string.Join(", ", lista.Take(lista.Count - 1)) + " y " + lista[^1];
        }
    }
}
