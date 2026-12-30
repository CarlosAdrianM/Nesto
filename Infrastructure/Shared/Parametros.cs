namespace Nesto.Infrastructure.Shared
{
    public class Parametros
    {
        public struct Claves
        {
            // Colocar por orden alfabético, por favor
            public const string AgenciasEnCuarentena = "AgenciasEnCuarentena";
            // NestoAPI#256: almacenes de stock de la plantilla de venta (CSV: "ALG,ALC,REI" o "ALG").
            // Contrato común con NestoAPI y NestoApp; la API es la fuente de verdad al cargar stocks.
            public const string AlmacenesPlantillaVenta = "AlmacenesPlantillaVenta";
            public const string AlmacenInventario = "AlmacénInventario";
            public const string AlmacenPedidoVta = "AlmacénPedidoVta";
            public const string AlmacenReposición = "AlmacénReposición";
            public const string AlmacenRuta = "AlmacénRuta";
            // Sugerencia 1183: "1" = cuando le mencionan en Novedades, una ventanita discreta en la esquina (sin sonido, se
            // cierra sola). Cualquier otro valor, sin fila o si no se puede leer = no. Lo cambia el usuario con el interruptor
            // del panel de la campana. Fila «(defecto)» = '0': Scripts/Sugerencia1183_AvisoEmergenteMenciones.sql (NestoAPI).
            public const string AvisoEmergenteMenciones = "AvisoEmergenteMenciones";
            // Carlos 30/12/26: cuándo vio o cerró el globo «Tiene N avisos sin leer de esta semana» de la campana («2026-12-30|1234|1»: día,
            // última notificación y veces ese día). No es un permiso ni lo cambia el usuario. Sin fila, vale lo de la memoria (sale otra vez al
            // reabrir Nesto). Fila «(defecto)» vacía: Scripts/GloboAvisosSinLeer_Parametro.sql (NestoAPI).
            public const string GloboAvisosSinLeerVisto = "GloboAvisosSinLeerVisto";
            // NestoAPI#536: "NO" = la campana no se conecta por SignalR para recibir los avisos al momento
            // (se queda con su sondeo de seguridad). Cualquier otro valor, o sin fila, = conectada.
            public const string AvisosTiempoReal = "AvisosTiempoReal";
            public const string CajaDefecto = "CajaDefecto";
            // NestoAPI#914 (Carlos 30/11/26: «el tablero de dirección lo ponemos solo para mí»): "1" (o "true", Parametros.EsSi) = se ve
            // Informes › Calidad › «Tablero de KPI» (y su entrada del menú lateral). Cualquier otro valor, sin fila o si no se puede leer = no se ve.
            // Fila «(defecto)» = '0' (script aparte, en NestoAPI).
            public const string CalidadVerTableroKpi = "Calidad.VerTableroKpi";
            public const string CuentaBancoTarjeta = "CuentaBancoTarjeta";
            public const string ConciliacionBancariaUltimoBanco = "ConciliacionBancariaUltimoBanco";
            public const string ConciliacionBancariaFechaDesde = "ConciliacionBancariaFechaDesde";
            public const string ConciliacionBancariaFechaHasta = "ConciliacionBancariaFechaHasta";
            public const string DelegacionDefecto = "DelegaciónDefecto";
            public const string DiarioCaja = "DiarioCaja";
            // Nesto#669: el diario en el que se abre la ventana «Diario contable» (el mismo parámetro que usa Nesto viejo)
            public const string DiarioPorDefecto = "DiarioPorDefecto";
            public const string EmpresaPorDefecto = "EmpresaPorDefecto";
            // Sugerencia 1141: "1" = en Clientes › Eventos se ven también las inscripciones anuladas; cualquier otro valor,
            // sin fila o si no se puede leer = no se ven. Lo guarda la pantalla al marcar o desmarcar «Ver anuladas».
            // Fila «(defecto)»: Scripts/Sugerencia1141_EventosVerAnuladas.sql (NestoAPI).
            public const string EventosVerAnuladas = "EventosVerAnuladas";
            // NestoAPI#828: "1", "true" o "sí" = la casilla «Facturar al imprimir etiqueta» de Agencias sale marcada (la misma regla
            // que F8 en Ariadna; se puede desmarcar). Fila «(defecto)» o del usuario.
            public const string FacturarAlImprimirEtiqueta = "FacturarAlImprimirEtiqueta";
            public const string FondoCaja = "FondoCaja";
            public const string FormaVentaDefecto = "FormaVentaDefecto";
            public const string ImpresoraAgencia = "ImpresoraAgencia";
            // NestoAPI#482: modo de servicio con el que nacen los pedidos (1..4; sin fila, 3). Contrato
            // común con NestoAPI y NestoApp; la API aplica el mismo valor a los clientes que no lo mandan.
            public const string ModoServicioPorDefecto = "ModoServicioPorDefecto";
            public const string ImpresoraAgenciaGLS = "ImpresoraAgenciaGLS";
            public const string ImpresoraBolsas = "ImpresoraBolsas";
            public const string ImpresoraCodBarras = "ImpresoraCodBarras";
            // NestoAPI#595 (slice 2): "API" = «Insertar» de Agencias crea el envío en el servidor (POST
            // api/EnviosAgencias/DesdePedido). Cualquier otro valor, sin fila o si no se puede leer = el camino de
            // siempre (InsertarRegistro). Script: NestoAPI Scripts/Nesto595_ParametroInsertarEnvioPorApi.sql.
            public const string InsertarEnvioPorApi = "InsertarEnvioPorApi";
            // NestoAPI#552 (fase 4): "API" = la etiqueta de GLS (agencia 1) la monta NestoAPI (GET api/EnviosAgencias/{id}/EtiquetaZpl)
            // y Tramitar / Tramitar todos de GLS van por POST api/EnviosAgencias/TramitarTodos. Cualquier otro valor, sin fila o si
            // no se puede leer = AgenciaASM como siempre. Script: NestoAPI Scripts/Nesto552_ParametroGlsPorApi.sql.
            public const string GlsPorApi = "GlsPorApi";
            // Nesto#340 (retirada de flags 20/08 y 21/08/26): MotorPdfExtractoContable, MotorPdfPedidoCompra,
            // MotorPdfPicking y MotorPdfEtiquetasTienda se retiraron — llevaban semanas al 100% en QuestPDF (defecto
            // incluido) y el camino RDLC era código muerto.
            // Nesto#490 / Nesto#340 (13/10/26): motor del PDF del mandato SEPA (el último RDLC, en NestoAPI).
            // "QuestPDF" → api/Clientes/MandatoPDF?...&motor=QuestPDF; cualquier otro valor o sin fila → RDLC.
            // El mandato va al CLIENTE: se activa usuario a usuario (fila "(defecto)" = RDLC).
            public const string MotorPdfMandatoSepa = "MotorPdfMandatoSepa";
            // Nesto#490 (panel lateral): "1" = el menú lateral (NavigationView) en lugar de la cinta; cualquier otro
            // valor, sin fila o si no se puede leer = la cinta. Se lee una vez al crear la ventana principal
            // (ConmutadorNavegacionLateral): el cambio se nota al reiniciar Nesto. El usuario lo cambia desde Parámetros
            // (catálogo de editables de NestoAPI). Filas: Scripts/Nesto490_NavegacionLateral.sql (NestoAPI).
            public const string NavegacionLateral = "NavegacionLateral";
            // Nesto#490 (panel lateral): "0" = el menú lateral sale abierto; cualquier otro valor o sin fila = compacto
            // (solo iconos). Lo guarda el propio panel cuando el usuario lo abre o lo cierra con su botón.
            public const string NavegacionLateralCompacta = "NavegacionLateralCompacta";
            // Nesto#655 (paso 0): "1" = la chincheta del menú lateral puesta (no se pliega solo); cualquier otro valor o sin
            // fila = se pliega solo al trabajar fuera de él. Lo guarda el propio panel; necesita la fila «(defecto)» = "0".
            public const string NavegacionLateralFija = "NavegacionLateralFija";
            // Sugerencia 1759 (Laura, Carlos 22/12/26): las entradas favoritas del menú lateral (grupo «Favoritos», arriba del todo).
            // Huellas de 6 caracteres de la CLAVE de cada entrada separadas por «;» (FavoritosMenu), como mucho 20. Lo guarda el propio
            // panel. Fila «(defecto)» = '' (sin favoritos): Scripts_Sugerencia1759_FavoritosMenu.sql. Sin la fila, no hay favoritos ni
            // se ofrece marcarlos (sin errores al usuario).
            public const string NavegacionLateralFavoritos = "NavegacionLateralFavoritos";
            // Nesto#340 (Agencias A4.3/A4.4, 23/09/26): PagarReembolsosPorApi y ModificarEnvioPorApi se
            // retiraron: validados en vivo, el camino de Entity Framework se borró y ya siempre va por la API.
            public const string PathNorma19 = "PathNorma19";
            public const string PathNorma43 = "PathNorma43";
            public const string PathNormaFB500 = "PathNormaFB500";
            // Sugerencia 1565 (Carlos 02/12/26): "1" = en el detalle del pedido, pestaña Líneas, el cuadro de datos de la línea va
            // plegado (la rejilla ocupa todo el ancho). Cualquier otro valor, sin fila o si no se puede leer = desplegado, como
            // siempre. Lo guarda el propio detalle al plegarlo o desplegarlo. Fila «(defecto)» = '0' en ParametrosUsuario (empresa 1).
            public const string PedidoVentaDatosLineaPlegados = "PedidoVentaDatosLineaPlegados";
            public const string PedidoVentaMostrarImagenes = "PedidoVentaMostrarImagenes";
            public const string PedidoVentaPapelMembrete = "PedidoVentaPapelMembrete";
            // Sugerencia 1627 (Paloma, Carlos 10/12/26): "1" (Parametros.EsSi) = «Pendientes de entregar» abre con «Una fila por pedido»
            // marcada (agrupada por pedido). Cualquier otro valor, sin fila o si no se puede leer = una fila por línea (como siempre). La guarda
            // la propia casilla. Fila «(defecto)» = '0': Scripts/Sugerencia1627_PendientesEntregarUnaFilaPorPedido.sql (NestoAPI).
            public const string PendientesEntregarUnaFilaPorPedido = "PendientesEntregarUnaFilaPorPedido";
            // NestoAPI#501: "1"/"SI"/"TRUE" permite crear o modificar un pedido que no pasa la
            // validacion del servidor (el "¿Desea crearlo de todos modos?"). Lo mira tambien
            // NestoAPI (PedidosVentaController.TieneParametroPermitirOmitirValidacion) y NestoApp.
            public const string PermitirCrearPedidoConErroresValidacion = "PermitirCrearPedidoConErroresValidacion";
            public const string PermitirCopiarSeguimientos = "PermitirCopiarSeguimientos";
            // Carlos 01/12/26 (Dirección): "1" (Parametros.EsSi) = en el detalle del pedido sale «Facturar lo servido» (menú «Más»).
            // La API mira SOLO la fila del propio usuario (la de «(defecto)» = 0 no da permiso; sin ella, 403). Script en NestoAPI:
            // Scripts/FacturarLoServido_Permiso.sql (Alfredo y Santiago = 1).
            public const string PermitirFacturarLoServido = "PermitirFacturarLoServido";
            // "1" o "true" (Parametros.EsSi) = el usuario busca y ve clientes de todos los vendedores (tiendas, centralita),
            // como Administración y Dirección: selector de clientes (incidencia 1506), plantilla, ficha comercial, rapports
            // y clientes de un producto. Fila «(defecto)» = '0'.
            public const string PermitirVerClientesTodosLosVendedores = "PermitirVerClientesTodosLosVendedores";
            // Sugerencia 1261 (Lidia, 13/11/26): "1" = al grabar un pedido desde la Plantilla de venta, además de abrirse el
            // pedido queda abierta una plantilla limpia para el siguiente cliente. Cualquier otro valor, sin fila o si no se
            // puede leer = como siempre (la plantilla se cierra). Empresa 1; la fila «(defecto)» va a '0'.
            public const string PlantillaMantenerAbierta = "PlantillaMantenerAbierta";
            // Nesto#654 (sugerencia 1432, María José; Carlos 24/11/26): "1" = al guardar en la plantilla un borrador que se había
            // CARGADO, se actualiza ese mismo borrador en vez de crear otro (y se puede elegir «guardarlo como uno nuevo»).
            // Cualquier otro valor, sin fila o si no se puede leer = como siempre (se crea otro). Empresa 1; «(defecto)» a '0'.
            public const string PlantillaBorradorActualizarCargado = "PlantillaBorradorActualizarCargado";
            // Sugerencia 1628 (Carlos 10/12/26): "1" (Parametros.EsSi) = en «Lista de Rapports», la búsqueda por una palabra trae los rapports
            // de todos los vendedores (solo si la API dice que puede: GET api/SeguimientosClientes/PuedeVerTodosLosVendedores). Cualquier otro
            // valor, sin fila o si no se puede leer = solo los de sus clientes. Lo guarda el interruptor de la pantalla. No es un permiso.
            // Fila «(defecto)» = '0': Scripts/Sugerencia1628_RapportsVerTodosLosVendedores.sql (NestoAPI).
            public const string RapportsVerTodosLosVendedores = "RapportsVerTodosLosVendedores";
            public const string RutaPedidosCmp = "RutaPedidosCmp";
            // Nesto#388: "1" = el panel de contactos/direcciones del SelectorCliente aparece
            // desplegado al seleccionar un cliente; cualquier otro valor (o ausencia) = colapsado.
            public const string SelectorClienteContactosExpandidos = "SelectorClienteContactosExpandidos";
            public const string SerieFacturacionDefecto = "SerieFacturaciónDefecto";
            // Nesto#537: "1" = la franja «Puede ofrecer» de la plantilla de venta sale plegada; cualquier otro valor, sin
            // fila o si no se puede leer = desplegada. La guarda la propia plantilla al plegarla o desplegarla.
            public const string SugerenciasPlantillaPlegadas = "SugerenciasPlantillaPlegadas";
            // Sugerencia 761: lo mismo para la cinta «Puede ofrecer» del rapport, que se recuerda aparte de la plantilla.
            // Fila «(defecto)»: Scripts/Sugerencia761_ParametroRapport.sql (NestoAPI). Sin ella, desplegada.
            public const string SugerenciasRapportPlegadas = "SugerenciasRapportPlegadas";
            // Carlos 18/11/26 (continuación de la sugerencia 1331): tamaño de letra del nombre y la dirección del cliente en el
            // selector de clientes: "Normal" (el de siempre), "Grande" o "MuyGrande". Sin fila, sin red o con otro valor = Normal.
            // Se lee una vez al arrancar (PreferenciaTamanoLetraSelectorCliente) y lo cambia el usuario en la ruedita del selector.
            // Fila «(defecto)» = 'Normal': Scripts/ParametroUsuario_TamanoLetraSelectorCliente.sql (NestoAPI).
            public const string TamanoLetraSelectorCliente = "TamanoLetraSelectorCliente";
            public const string UltimaVersionNovedades = "UltimaVersionNovedades";
            // NestoAPI#495: el Id de la última novedad (ámbitos Nesto y NestoAPI) que se ha avisado al arrancar. Vacío = la
            // primera vez (se apunta por dónde va sin enseñar el histórico). Fila «(defecto)»: Scripts/Issue495_UltimaNovedadVista.sql (NestoAPI).
            public const string UltimaNovedadVista = "UltimaNovedadVista";
            public const string UltNumProducto = "UltNumProducto";
            public const string UltTipoSeguimientoCliente = "UltTipoSeguimientoCliente";
            public const string UsarBusquedaContextualAND = "UsarBusquedaContextualAND";
            public const string UsuarioAvisoImpagadoDefecto = "UsuarioAvisoImpagadoDefecto";
            public const string Vendedor = "Vendedor";
            public const string VistoBuenoVentas = "VistoBuenoVentas";
        }

        /// <summary>
        /// Un parámetro de sí/no está activado: «1» o «true» (sin mayúsculas ni espacios que importen). Nulo, vacío
        /// o cualquier otro valor = no. Es el criterio de la ficha comercial; los sitios que comparaban solo con «1»
        /// lo usan desde la incidencia 1506 (27/11/26).
        /// </summary>
        public static bool EsSi(string valor)
        {
            string texto = (valor ?? string.Empty).Trim();
            return texto == "1" || string.Equals(texto, "true", System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
