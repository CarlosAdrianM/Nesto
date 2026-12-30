# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

Nesto is a WPF desktop application built with .NET Framework 4.8 (legacy VB.NET) and .NET 8 (newer C# modules) using Prism framework for modularity. The application provides a comprehensive ERP system for distribution companies, including sales orders, customer management, inventory, and various business operations.

## Solution Structure

- **Nesto**: Main WPF application project
- **Nesto.Models**: Data models (VB.NET, net8.0-windows)
- **Nesto.ViewModels**: Global ViewModels
- **Infrastructure**: Cross-cutting services
- **ControlesUsuario**: Reusable WPF controls (C#, .NET 8)
- **Modulos/**: Prism modules
  - **PedidoVenta/**: Sales orders module (VB.NET)
    - **PedidoVenta/**: Main module
    - **PedidoVentaTests/**: Unit tests (C#, MSTest, FakeItEasy)
  - **PlantillaVenta/**: Sales template module (VB.NET)
  - **Cliente/**: Customer management module
  - **Inventario/**: Inventory module
  - And others...

## Building and Testing

### Build
**IMPORTANT**: The main application uses .NET Framework 4.8 and requires MSBuild (Visual Studio). Mixed projects (.NET Framework + .NET 8) require Visual Studio.

```bash
# CORRECT: Use MSBuild (requires Visual Studio installed)
msbuild Nesto.sln /t:Build /p:Configuration=Debug

# INCORRECT: Do NOT use dotnet CLI - it will fail with MSB4803
# dotnet build Nesto.sln  # ❌ This will NOT work for .NET Framework projects
```

**For Claude Code users**: Since MSBuild is typically not available in the Claude Code environment, assume code changes are syntactically correct after making them. The project must be built in Visual Studio by the user.

### Running Tests
Tests can be run using the .NET CLI for test projects that target .NET 8:
```bash
# Note: Tests may fail to compile if they reference .NET Framework projects
# Best practice: Run tests from Visual Studio Test Explorer

# Attempt to run tests (may require full Visual Studio environment)
dotnet test Modulos/PedidoVenta/PedidoVentaTests/PedidoVentaTests.csproj
```

## Architecture

### Prism Modularity
The application uses Prism for modular architecture:
- Each business module is a separate Prism module
- Modules communicate through Event Aggregator
- Dependency injection via Prism container

### MVVM Pattern
- **Views**: XAML files (WPF)
- **ViewModels**: Implement `BindableBase` and `INavigationAware`
- **Models**: Located in Nesto.Models project

### Data Access
- **Legacy code**: Entity Framework Database-First (VB.NET)
- **New code**: API consumption (NestoAPI) via HTTP clients
- Goal: Minimize direct database access, prefer API calls

### Key ViewModels

#### DetallePedidoViewModel
Located in: `Modulos/PedidoVenta/PedidoVenta/ViewModels/DetallePedidoViewModel.vb`

Responsible for:
- Creating and editing sales orders
- Managing order lines
- Price and discount calculations
- Integration with SelectorCliente control

Key properties:
- `pedido`: PedidoVentaWrapper (current order)
- `ClienteCompleto`: ClienteDTO (full customer info including empresa and contacto)
- `DireccionEntregaSeleccionada`: Delivery address

#### PlantillaVentaViewModel
Located in: `Modulos/PlantillaVenta/ViewModels/PlantillaVentaViewModel.vb`

Responsible for:
- Sales order creation wizard
- Template-based order creation
- Similar functionality to DetallePedidoViewModel but with different UI flow

### Reusable Controls

#### SelectorCliente
Located in: `ControlesUsuario/SelectorCliente/`

WPF control for customer selection with:
- Dependency properties: `Empresa`, `Cliente`, `Contacto`, `ClienteCompleto`
- Two-way data binding support
- Integration with customer search API

## Important Patterns and Conventions

### Language Usage
- **VB.NET**: Legacy modules (PedidoVenta, PlantillaVenta, etc.)
- **C#**: New code, tests, and some shared libraries
- When modifying VB.NET code, maintain VB.NET syntax

### Testing
- Use MSTest framework with `[TestClass]` and `[TestMethod]`
- FakeItEasy for mocking dependencies
- Test pattern: Arrange-Act-Assert (AAA)
- Recent test additions focus on TDD approach (Red-Green-Refactor)

### String Handling
- Database strings often padded with spaces (legacy system)
- Use `.Trim()` extensively when working with entity properties
- Client numbers, vendors, products use fixed-length string keys

### XAML Binding
- Use `RelativeSource` for ancestor bindings
- Two-way binding with `Mode=TwoWay` for editable properties
- Dependency properties for custom controls

## Key Business Rules

### Sales Orders
- Orders created from DetallePedidoViewModel and PlantillaVentaViewModel should be consistent
- Key fields:
  - `origen`: Origin company (from ClienteCompleto.empresa)
  - `contactoCobro`: Billing contact (from ClienteCompleto.contacto, temporary until proper API field exists)
  - `contacto`: Delivery contact (from DireccionEntregaSeleccionada.contacto)

### Customer Management
- ClienteDTO contains customer information
- Distinction between billing contact (contactoCobro) and delivery contact (contacto)

### Proyectos: cuenta de explotación de cada curso del SEPE, feria o evento (gemela de NestoAPI#901, 25/11/26)
- Contabilidad › Proyectos (cinta, grupo «Proyectos»; menú lateral Administración › Contabilidad, «Proyectos (cuenta de explotación)»), solo
  Administración, Dirección e Informática, como la API. Módulo Cajas: `ProyectosView` + `ProyectosViewModel` (pestaña «Proyectos»), con
  `ApuntesProyectosViewModel` («Apuntes por imputar») y `CuentaExplotacionProyectoViewModel` («Cuenta de explotación»); `IProyectosService`
  (api/Proyectos; los errores { Message, Codigo } llegan como `ProyectosApiException` con su `Codigo`; sin las tablas, 503 SIN_TABLA →
  «Los proyectos todavía no están activados en el servidor.» y debajo lo de la API).
- LO QUE DECIDE LA PANTALLA (puro, con tests en CajasTests/ProyectosTests.cs): `CalculoRepartoApunte` (pendiente en vivo, partes iguales con el
  céntimo de ajuste en la última, lo que no deja guardar: fila sin proyecto, importe ≤ 0 o con más de 2 decimales, proyecto repetido, suma > apunte
  + 1 céntimo) y `ReglasPantallaProyectos` (tipos, faltas del alta, tabla de la comparativa con columnas P0, P1… y el código en Caption). Las reglas
  de verdad siguen en la API.
- Reparto: el PUT SUSTITUYE el reparto del apunte con el `ImporteApunte` leído; 409 APUNTE_CAMBIADO → se relee el apunte y se dice. Las partes de
  proyectos cerrados se enseñan pero no se tocan («Todo» y «partes iguales» reparten lo demás). Los `Avisos` van en el panel, sin bloquear.
  Varios apuntes elegidos → «Imputar los elegidos enteros» a un proyecto: un PUT por apunte, con confirmación y resumen de lo que no se ha podido.
  Las filas de la rejilla (`FilaApunteProyecto`) se actualizan en su sitio para no perder la selección.

### Proyectos: la concesión de un curso subvencionado (gemela de NestoAPI#901 corte 2b, Carlos 03/12/26)
- Contrato en NestoAPI `docs/claude/facturacion-contabilidad.md` («la concesión de un curso subvencionado»): asiento 47080001 al debe / 52200000
  al haber, documento = código del curso (MPE0210), lo concedido pasa a ser el presupuesto de ingresos.
- Pestaña «Proyectos», bloque «Concesión» al lado de «Horas ejecutadas», solo en proyectos `CursoSEPE` (`ConcesionProyectoViewModel`).
  Registrada: expediente, fecha, importe, asiento, reconocido, pendiente de ejecutar y de cobrar, y los cobros. Sin registrar: «Registrar la
  concesión…» (diálogo `ConcesionProyectoDialog` + `ConcesionProyectoDialogViewModel`) y el desplegable «Adoptar una concesión hecha a mano…».
- El diálogo calca «Contabilizar horas…»: «Ver el asiento» (ensayo) y «Contabilizar la concesión» solo con el ensayo de los mismos datos. 409
  CONCESION_A_MANO no es un error: su mensaje en un recuadro con «Adoptar la que ya está contabilizada» y «Contabilizar de todos modos»
  (repite el ensayo con Confirmar; luego se contabiliza con él). El nº de orden para adoptar es el campo `NumeroOrdenApunte` del cuerpo del
  409 (NestoAPI 078de663; `ProyectosApiException.NumeroOrdenApunte`, null en los demás errores); el texto del mensaje («nº de orden N»,
  `NumeroOrdenDelMensaje`) solo de respaldo con una API anterior (`ReglasConcesionProyecto.NumeroOrdenConcesionAMano`). Sin ninguno de los
  dos, el botón se desactiva y el estado manda a «Adoptar una concesión hecha a mano».
- API anterior: `LeerConcesion` devuelve null con el 404 «No HTTP resource» (`ProyectosApiException.ServidorAntiguo`) y el bloque no sale más
  en esa pantalla. Columnas «Pte. ejecutar» y «Pte. cobrar» en la lista (vacías sin concesión). Tests: CajasTests `ProyectosConcesionTests`.

### Proyectos: el coste de la profesora en nómina (gemela de NestoAPI#901 corte 2c, Carlos 09/12/26)
- Contrato en NestoAPI `docs/claude/facturacion-contabilidad.md` («el coste de la profesora en nómina»): coste hora = (Coste Cargo E + Prorrata
  Mes) / Hor. Trabajada, por las horas del curso, repartido en los apuntes NOMINA de sueldo, prorrata (64000000) y SS (64200000) del mes.
- Botón «Imputar el coste de la profesora…» en la pestaña «Proyectos» (solo `CursoSEPE` abierto) → diálogo `CosteProfesoraProyectoDialog` +
  `CosteProfesoraProyectoDialogViewModel`: mes (el anterior por defecto), profesora y delegación (de la ficha), las cuatro cifras del «Resumen
  Nómina» y las horas de curso (las de las ejecuciones de ese mes, de `GET …/CostesProfesora` → `HorasPorMes`; las escritas a mano no se cambian
  al cambiar el mes). «Ver el reparto» (ensayo: coste hora, los tres apuntes y lo que va desde cada uno) e «Imputar» solo con el ensayo de los
  mismos datos; al cerrar tras imputar se refresca la lista.
- Los 409 no son ventanas: su mensaje en un recuadro. COSTE_YA_IMPUTADO → casilla «Sustituir lo ya imputado» (también sale si `Costes` ya tiene
  ese mes); APUNTE_YA_IMPUTADO_AL_PROYECTO → «Imputar aunque…» (Confirmar); APUNTES_NOMINA_DUDOSOS → los candidatos
  (`ProyectosApiException.Candidatos`, del campo `Candidatos` del cuerpo) con «Usar este», que pone el nº de orden en su parte.
- Ficha: Profesora y «Delegación de la profesora»; al editar, vaciarlas manda "" (la API las quita), en un alta null. Reglas puras en
  `ReglasCosteProfesora` (Models/CosteProfesoraProyectoModel.cs). API anterior: `LeerCostesProfesora` = null y el diálogo lo dice. Tests:
  CajasTests `ProyectosCostesProfesoraTests`.

### Facturar fin de mes: vista previa de las empresas 1 y 3 antes de facturar (sugerencia 1522, gemela de la API, 01/12/26)
- Por qué: el fin de mes del 30/11/26 salió mal y Facturación (Alfredo) quiere verlo todo antes de facturar, sobre todo para cambiar plazos
  de pago. Contrato en NestoAPI `docs/claude/facturacion-contabilidad.md` («Fin de mes: una factura por contacto…»).
- Dónde: el mismo punto de entrada de siempre, «Facturar fin de mes» del menú del detalle del pedido (`AbrirFacturarFinDeMesCommand`, solo
  Administración, Facturación, Dirección e Informática). Diálogo `FacturarFinDeMesDialog` + `FacturarFinDeMesDialogViewModel` (módulo
  PedidoVenta), con `DialogoNesto.SinBloquear`: NO bloquea Nesto, para poder abrir un pedido y volver.
- Al abrir pide `POST api/FacturacionRutas/FinDeMes/Previa` de la empresa 1 y de la 3 (la API no tiene «todas»: `Empresa` vacía es la 1)
  y las enseña juntas (filtro por empresa, texto y «solo los que superan los 60 días»). Cada fila (`GrupoFinDeMesFila`) es una factura:
  cliente, contacto, nombre y dirección, albaranes, base, total, forma y plazos de pago, aviso; al seleccionarla, sus pedidos con sus
  albaranes y «Abrir pedido» (`IAbridorPedidos`). «Actualizar» vuelve a pedir la previa y conserva por `Clave` lo marcado y lo aceptado.
- Marcar: casilla por grupo (marcada por defecto); «Excluir el cliente» quita todos sus grupos DE ESA EMPRESA y va en `ClientesExcluidos`
  de esa empresa (a la previa NO se mandan, para que sus grupos sigan en la lista y se puedan volver a incluir). Totales de lo marcado arriba.
- Cliente con varios contactos: «Juntar todos sus contactos en una factura» / «Una factura por contacto» → confirmación, `PUT
  …/FinDeMes/Clientes/{cliente}` (queda guardado para los meses siguientes) y se vuelve a pedir la previa entera.
- Plazo legal de 60 días (contrato real desde 01/12/26 tarde): `PlazoLegal` {Calculable, Supera, DiasMaximos, AlbaranMasAntiguo,
  FechaEntregaMasAntigua, UltimoVencimiento, Dias, DiasDeExceso, Vencimientos[], FormaPago, PlazosPago, Texto} por grupo (también en
  `Facturas[i]` y en el saltado `PLAZO_LEGAL_SIN_ACEPTAR`) y `GruposQueSuperanPlazoLegal` {Cantidad, Claves, DiasMaximos}. El grupo con
  `Supera` sale en naranja con su `Texto`, NO se marca solo ni se deja marcar hasta «Facturar aunque supere los 60 días», que lo manda en
  `PlazoLegalAceptado`; antes de facturar, segunda confirmación que los enumera («Se avisará a Administración»). En el detalle del grupo,
  los vencimientos previstos y los días desde la entrega más antigua (`TextoDetallePlazoLegal`); con `Calculable` = false, «no se ha podido
  calcular» sin bloquear.
- «Al completar el pedido» sin completar (decisión de Carlos, 01/12/26): el grupo con `SinCompletar` / `PedidosSinCompletar` [{Pedido,
  LineasPendientes}] sale SIN marcar, en azul y con «Pedido sin completar: quedan N líneas por servir en el pedido X» (señal distinta de la
  del plazo legal), filtro «Solo sin completar»; se puede marcar a mano (la confirmación de facturar dice que se factura lo servido). Lo que
  se marca o desmarca a mano se recuerda (`GrupoFinDeMesFila.MarcadoAMano`): al «Actualizar», lo no tocado vuelve a su valor por defecto
  (`CopiarDecisionesDe`). «Marcar los visibles» con grupos sin completar o que superan el plazo legal entre los visibles pregunta antes
  (porDefectoNo): «Sí» los marca también (los del plazo legal, aceptándolos); «No», solo los demás.
- Fecha de cada albarán: `Pedidos[j].AlbaranesDetalle` [{Numero, Fecha}]; en el detalle «700001 (03/11/2026), …» y en la fila la columna
  «Alb. más antiguo». Sin el detalle, solo los números.
- «Cambiar forma y plazos» (columna de forma y plazos de pago): panel sobre la lista con `SelectorFormaPago`/`SelectorPlazosPago` de
  ControlesUsuario (los del detalle del pedido: empresa y cliente del grupo). Al elegir, `PUT api/FacturacionRutas/FinDeMes/Grupos/Plazos`
  con `Ensayo` = true (`FormaPago` null si no cambia; `FechaCorte` la de la previa; `Clave` y `Huella` del grupo) y enseña cómo quedaría
  (vencimientos, días, «Deja de superar los 60 días» / «Pasaría a superar…», cada pedido antes → después y los `Avisos`); «Aplicar» solo con
  un ensayo vigente de lo elegido, con `Ensayo` = false: sustituye la fila por el `Grupo` devuelto (huella nueva) conservando lo marcado a
  mano (si ya no supera y no se tocó, queda marcado). 400/409 se enseñan tal cual (`ErrorApiFinDeMesException.StatusCode`); con 409 la
  lista queda desactualizada y el panel ofrece «Actualizar» (que cierra el panel). Un ensayo cada vez (si se cambia mientras, se repite).
- Retenidos (tope el día 15 del mes siguiente): «Retener hasta el día 15» en cada grupo (recomendado; pide el motivo obligatorio con
  `GetText`, `PUT …/FinDeMes/Retenciones/{cliente}` {Empresa, Motivo} sin `Mes`: el de la API por defecto) y vuelve a pedir la previa;
  «Excluir el cliente» queda para «solo en esta pasada» (tooltips `TEXTO_AYUDA_RETENER` / `TEXTO_AYUDA_EXCLUIR`). Pestaña «Retenidos»
  con la lista `Retenidos` de la previa (quién, motivo, mes, hasta, albaranes, base) y «Levantar la retención» (confirmación, `DELETE
  …/Retenciones/{cliente}?empresa=&mes=yyyy-MM`, previa otra vez). Los saltados `RETENIDO` no salen en «No entran» (tienen su pestaña) y,
  al facturar, no son huella cambiada.
- Albaranes del mes anterior sin facturar: con cada previa, `GET api/FacturacionRutas/AlbaranesMesAnteriorSinFacturar` (sin parámetros: la
  1 y la 3, el mes anterior). Si hay algo, aviso rojo arriba con su `Texto` y «Ver el detalle» → pestaña de solo lectura (retenidos, sin
  retener y a 0 €, con «Abrir pedido»). Si la llamada falla, la pantalla sigue sin el aviso.
- Facturar: confirmación (porDefectoNo) y una llamada por empresa con `GruposConfirmados` [{Clave, Huella}] (la empresa sin grupos marcados no
  se llama: lista vacía = 400) y la fecha de corte de la previa. Los facturados salen de la lista. De los `Saltados` solo se enseñan los
  grupos confirmados (los no marcados o excluidos vuelven como «No estaba entre los grupos confirmados»/«Excluido» y no se pintan); un
  confirmado saltado que no sea `PLAZO_LEGAL_SIN_ACEPTAR` ni `RETENIDO`, o un aviso «ya no está en el fin de mes», es huella cambiada: se
  dice, la lista queda desactualizada y no se puede volver a facturar sin «Actualizar».
- Guarda de doble ejecución: `Ocupado` se pone antes de las confirmaciones (y antes de pedir el motivo de una retención) y deshabilita
  todo; la ventana no se cierra mientras. Los errores de la API del fin de mes llegan como `ErrorApiFinDeMesException` (texto tal cual y
  código de estado). Tests en PedidoVentaTests (`FacturarFinDeMesDialogViewModelTests`, `ServicioFacturacionRutasFinDeMesTests`).

### Detalle del pedido: facturar lo servido, los 60 días al crear la factura y mensajes de Nesto#658 (gemela de la API, 01/12/26)
- Contratos en NestoAPI `docs/claude/facturacion-contabilidad.md` («Facturar lo servido», «Plazo legal de 60 días también al facturar un
  pedido suelto…», NestoAPI#915) y `docs/claude/pedidos-venta.md` («Todo ahora» con el albarán ya hecho). Código en
  `DetallePedidoViewModel.Facturacion.vb`; los errores de facturación llegan como `ErrorApiFacturacionException` (StatusCode, Codigo,
  `TextoApi` = el texto de la API sin el código delante, `PlazoLegal` de `error.details.PlazoLegal`; el bloque es `PlazoLegalFinDeMesDTO`).
- «Facturar lo servido…» (menú «Más» de la botonera): solo con `PermitirFacturarLoServido` = 1 (se lee en `AlLlegar`; la API mira
  solo la fila del usuario) y algo en estado 2. `POST api/Facturas/FacturarLoServido` con `Ensayo` = true → `FacturarLoServidoDialog`
  (qué entra, qué se queda, pago, vencimientos, plazo legal; con `Supera`, casilla «Facturar aunque supere los 60 días…»; «Cancelar» por
  defecto) → la factura con `PlazoLegalAceptado` true (aceptado) o false (no supera: un cambio desde el ensayo da el 409 y se pregunta).
  Después recarga y `TrasCrearFacturaAsync`. Guarda de doble clic (`_facturandoLoServido`).
- «Crear factura» y «Crear albarán y factura» (los dos acaban en `POST api/Facturas/CrearFactura`) mandan `PlazoLegalAceptado` = false
  (`CrearFacturaConPlazoLegalAsync`); con el 409 `PLAZO_LEGAL_SIN_ACEPTAR`, el texto y «¿Facturar de todos modos? Se avisará a
  Administración.» (No por defecto); «Sí» repite con true. Facturar rutas no pregunta nunca (no se ha tocado).
- La confirmación de «Crear factura» dice qué entra y qué se queda sin servir (`TextoConfirmacionCrearFactura`, con lo cargado). El error
  `FACTURACION_AL_COMPLETAR_CON_PENDIENTES` (y el de la P.O.) se enseña tal cual (`TextoErrorCrearFactura`).
- Bajo el combo «Facturación»: el motivo de cada modo que no se puede elegir (`SelectorModos.TextoMotivosNoPermitidos`) y
  `Facturacion.AvisoTodoAhora` de OpcionesModos mientras «Todo ahora» siga elegido. «Servir» y «Facturación» llevan su ayuda breve.
- Nesto#658 punto 1 («modificado por Javier» y luego «usted mismo», 03/12/26): la causa es que un «Crear factura» que la API rechaza
  (p. ej. «Al completar» con líneas sin albarán) YA ha escrito en el pedido (visto bueno y recálculo de las líneas en `ServicioFacturas`)
  sin cambiar quién ni cuándo: cambia la versión y el 409 se lo atribuye al último que tocó el pedido con nombre. En Nesto
  (`DetallePedidoViewModel.VersionPedido.vb`, región Nesto#658): tras «Crear albarán», «Crear factura» o «Crear albarán y factura» que
  fallan, `PonerseAlDiaTrasFalloAlFacturarAsync` mira la versión; con la misma `HuellaContenido` y nada sin guardar, relee el pedido sin
  decir nada; si no, la banda. Y la banda/el 409 no atribuyen el cambio (`TextoBandaSinAutor`, «no consta quién…») cuando quien da la
  API ya estaba en la versión de la pantalla: anterior a `VersionConocidaDesde` (hora de antes de cargar, guardar o refrescar, margen
  `SEGUNDOS_MARGEN_RELOJ` = 30) o el propio último guardado de la pantalla (mismo usuario sin dominio, dentro del guardado). «Crear
  albarán y factura» confirma con `TextoConfirmacionCrearAlbaranYFactura` (al albarán, las líneas en curso con fecha hasta hoy, como
  prdCrearAlbaránVta). Tests: PedidoVentaTests `PedidoCambiadoSinAutorTests`. Lo que haría falta de la API para cerrarlo del todo: que el
  recálculo y el visto bueno de un «Crear factura» rechazado no cambien la versión (o que se deshagan), o que la API diga en el 409 qué
  ha cambiado.
- Nesto#658 punto 2, la salida «Poner los plazos de la ficha (1/30) y facturar por entregas»: SIN hacer, la API no da los plazos de la
  ficha que mira `ModosFacturacionPermitidos`; haría falta, p. ej., `PlazosPagoFicha`/`FormaPagoFicha` en `Facturacion` de POST
  api/PedidosVenta/OpcionesModos. Mientras, «Facturar lo servido».
- «Enviar valorado al correo de facturación…» (menú «Más», documentos; incidencia 1534): `POST api/PedidosVenta/{empresa}/{pedido}/
  EnviarValoradoAFacturacion` (ensayo → confirmación con destinatarios y, con `NecesitaConfirmacion`, el `Aviso`; «Cancelar» por defecto →
  `Ensayo` = false, `Confirmado` = true). Servicio `IServicioValoradoFacturacion` en ControlesUsuario. No hay descarga con precios.
- Informes › «Ventas» es un `RibbonSplitButton` (sugerencia 1533): clic = el oficial; la flecha, `separarUnionLaser=true` con las mismas
  fechas y otro fichero temporal. `LectorCinta` convierte el desplegable y cada entrada de su flecha en botones del panel lateral.

### Lista de pedidos: aviso de los pedidos pendientes de autorización (Nesto#657, sugerencia 1523, Carlos 01/12/26)
- Decisión de Carlos: la solicitud de autorización NO es un pedido (no tiene número ni estado) y NO va en `ListaPedidos` ni en sus
  recuentos/totales: va en un aviso encima de la lista (`AvisoAutorizacionesPendientes` + `AvisoAutorizacionesPendientesViewModel` en
  `ControlesUsuario/Notificaciones`, expuesto como `ListaPedidosVentaViewModel.AvisoAutorizaciones`). Solo se ve con alguna Pendiente.
- Datos: `GET api/PedidosVenta/Autorizaciones?pendientes=true&mias=false` (`IServicioAutorizacionesPendientes`, Singleton en
  ComposicionNesto): las suyas y las que puede autorizar. `PuedeAutorizar` (NestoAPI#909) → «pendiente de que usted lo autorice»;
  si no, «pendiente de que se lo autoricen» (con una API sin los campos, por el solicitante). Las pendientes NO caducan en el listado
  (API, 01/12/26: con `pendientes=true` salen todas, `ReglasAutorizacionPedido.EntraEnListado`; las resueltas, sus 30 días).
- «Ver la solicitud» / «Ver» navega como la campana: `MainRegion`, `AutorizacionesPedidoView`, `Datos["id"]`. Se lee al cargarse el
  control y con `IAvisosEnTiempoReal.HayNotificacionesNuevas` (se suscribe en Loaded y se quita en Unloaded); sin temporizadores. Si la
  API falla, sin aviso.
- Si la resuelve OTRO (autoriza, deniega o quien la pidió la anula), la API manda a los demás que podían autorizarla el aviso de campana
  `AutorizacionPedidoCerrada` (`NotificacionBuzon.TIPO_AUTORIZACION_PEDIDO_CERRADA`; «… ya lo ha autorizado Y: es el pedido N.»). Al
  guardarlo en el buzón llega `hayNotificacionesNuevas` y este aviso se vuelve a leer solo (la resuelta desaparece). Al pulsarlo en la
  campana: con `Datos["pedido"]`, se abre ese pedido sin preguntar; sin él (denegada/anulada), la ventana «Autorizaciones de pedidos» en
  esa solicitud. Tests en ControlesUsuario.Tests (`CampanaNotificacionesViewModelTests`, `AvisoAutorizacionesPendientesTests`).
- Recordatorio (API, job de L-V a las 9:20 sin festivos): a quien puede autorizarla, la pendiente de más de un día laborable, una vez al día,
  con el tipo del aviso inicial (`AutorizacionPedidoPedida` + `Datos["recordatorio"]`: abre la ventana en la solicitud); y a quien la pidió.

### Globos que apuntan a la campana: avisos sin leer y dudas técnicas del asesor (Carlos 30/12/26)
- Para quien no abre nunca la campana. `ControlesUsuario/Notificaciones/GlobosCampana`: `ReglaGlobosCampana` (pura: si sale cada uno, el texto
  y cuál primero), `GestorGlobosCampana` (lo crea MainWindow) y `PresentadorGloboCampanaWpf`. Sin temporizadores ni llamadas nuevas al buzón:
  se reevalúa con `CampanaNotificacionesViewModel.SinLeerActualizadas` (cada refresco del contador).
- Avisos: no leídos de los últimos 7 días (de las 50 más nuevas que ya lee la campana; si todas lo son, «50 o más»). Visto = «Ver», «Cerrar» o
  abrir la campana: no vuelve hasta mañana o, una sola vez más ese día, si llega uno nuevo. Se recuerda en el parámetro de usuario
  `GloboAvisosSinLeerVisto` (NestoAPI `Scripts/GloboAvisosSinLeer_Parametro.sql`).
- Dudas: `IServicioAsesor.DudasPendientesLeidas` (salta con `SoyFormadora` y `Dudas/Pendientes`, que ya se pedían) → `InicioAsesorViewModel` →
  MainWindow. En cada arranque mientras queden; «Ahora no» y «Contestar» (`AbrirDudaCommand`) valen hasta el siguiente. Con 0, se quita solo.
- De uno en uno: las dudas delante; al cerrarlas, el de los avisos (tras «Contestar», en el siguiente refresco). Con el panel de la campana
  abierto, ninguno. Con los consejos (tabla Globos, misma ancla) se turnan: `PresentadorGlobos.OcuparConGloboFijo`/`SoltarGloboFijo` y
  `ConsejosTerminados`. No capturan Esc ni el foco. El Popup es común (`PopupGlobo`); junto al borde derecho, la flecha va a la derecha.
- Tests: ControlesUsuario.Tests `GlobosCampanaTests`, BuscadorTests `DudaTecnicaTests`.

### El texto de fondo de la barra rota con ejemplos de preguntas (Carlos 30/12/26)
- Barra de la pantalla principal (`InicioAsesorView`): «Busque una pantalla, un producto, un vídeo o haga una pregunta técnica» → a los 2 s
  «Ejemplo: …» → el inicial → otro ejemplo. `RotacionTextoAyuda` (pura, con `ITemporizadorRotacion`; `INTERVALO`); la vista pone el
  `DispatcherTimer` al cargarse y lo suelta al descargarse. Solo corre con la caja vacía, la vista visible y la ventana activa (RDS). Sin fundidos.
- Ejemplos: `GET api/Buscador/Asesor/Ejemplos?maximo=20`, una vez por sesión; con error, 404, 403 o lista vacía el texto se queda fijo, sin
  aviso. Agotados, se barajan sin repetir seguido el último. Flecha derecha con la caja vacía: escribe el ejemplo que se ve, sin preguntarlo
  (Tab no: salta a las tarjetas de debajo).
- Un `Tipo` de respuesta que Nesto no conoce (p. ej. solo se ha escrito una referencia) enseña su `Aviso`, sin juego y nunca en blanco
  (`ReglasPantallaAsesor.EsTipoDesconocido`). Tests: BuscadorTests `RotacionTextoAyudaTests`.

### Al volver a Nesto, el foco a la barra del buscador (Carlos, 30/12/26)
- `InicioAsesorView.RecuperarFoco` al activarse o restaurarse la ventana y al reconectar la sesión; cuándo sí y cuándo no, en `ReglaFocoBuscador` (pura). No si hay un modal, otra pestaña delante o se estaba escribiendo en otra caja. Volviendo con un clic se espera a soltar: quitarle el foco a un botón pulsado anula el clic.

### La carta «¿Es correcta esta respuesta?», mezclada entre los retos (Carlos, 30/12/26)
- `AsesorViewModel.CargarRetoAsync` pide ANTES `Verificaciones/Siguiente?mezcla=true`: con carta, sale ella (`EnVerificacion`, `VerificacionAsesorViewModel`) y «Siguiente» lleva al reto que tocaba; 204 o cualquier error (404 sin publicar, 503 sin tablas) = el reto de siempre. Desde la portada NO se mezcla: sale el reto que enseña.
- «Sí» y «No lo sé» se mandan al momento; «No» y «En parte» piden el motivo en la carta. Neutra: nunca quién preguntó, qué votaron otros ni `Sabe`. Un 409 se dice encima de lo siguiente (`AvisoVerificacion`).
- Supervisión: pestaña «Respuestas verificadas» de Asesor · Gestión (solo lectura); si la API no lo tiene, lo dice solo esa pestaña. Las formadoras ven las que están en revisión en la pestaña «Asesor» (`PuedeVerRevision`, el mismo `ListaVerificacionesView`); con 403, 404 o 503 no sale el botón.
- Preguntar con `Tipo` «noEsPregunta»: el aviso, el enlace a la ficha de `ProductoBuscado` (no si está anulado), sin juego y sin que un trivial obligatorio lo retenga; `Puntos.Motivo` sale en pequeño junto a los puntos.

### Enlace de pago de un pedido con su número (NestoAPI#849, 01/12/26)
- Los caminos que crean un enlace con un pedido a la vista pasan todos por `EnviarCobroTarjeta`: detalle del pedido
  (`PedidoVentaService`), plantilla de venta al crear el pedido (`PlantillaVentaService`) y la pestaña Pedidos de la ficha del cliente
  (`ClienteComercialViewModel.EnviarEnlacePagoPedidoAsync`, con `IPedidoVentaService`). Mandan `PedidoRelacionado` = número del pedido
  (`RespuestaEnlacePago.PedidoRelacionado`, solo un número positivo) junto al concepto de siempre; la API lo guarda en el enlace.
- Devuelven `RespuestaEnlacePago` (ControlesUsuario.Models: `UrlPaginaPago` y `Avisos` [{Codigo, Texto}] de `RespuestaIniciarPago`). Con el
  aviso `PedidoNoGuardado` (no existe o es de otro cliente; el enlace se ha creado igual) se añade «Aviso: <texto de la API>» al mensaje de
  siempre, como notificación, no como error (`TextoAviso`). Los demás avisos (contra reembolso…) se conservan pero no se enseñan, como antes.
- La reclamación de deuda de la ficha del cliente (sin pedido) no manda `PedidoRelacionado`.
- Auditoría de enlaces de pago (Cajas, `GET api/Pagos/Auditoria`): columna «Pedido» con `PagoTPVAuditoriaDTO.Pedido` (`EnlacePagoAuditoriaModel.Pedido`).
- Tests: PedidoVentaTests (`EnlacePagoPedidoRelacionadoTests`), ViewModels.Tests (`ClientesViewModelCobroPedidoTests`), CajasTests.

### Prepagos automáticos: origen y solo lectura (medida 3 de los prepagos de la API, 01/12/26)
- `PrepagoDTO.Origen` (Nesto.Models; nombre y valores de `PrepagoDTO.Origen` / `OrigenesPrepago` de la API): Nothing = a mano; «APP»,
  «ENLACE_TPV», «PAGO_PLAZOS», «CANAL_EXTERNO» = automático (dinero que ya está en el banco: la API rechaza con 400
  `PREPAGO_AUTOMATICO` que se le cambie importe, cuenta o fecha de cobro, o que se quite). `EsAutomatico` solo con un origen que la API
  conoce (uno desconocido la API lo trata como a mano). `EsAutomatico`, `TextoOrigen` y `AyudaOrigen` llevan `JsonIgnore`.
- CanalesExternos (Amazon, Miravia y las tiendas PrestaShop) crea el prepago con `Origen = PrepagoDTO.ORIGEN_CANAL_EXTERNO`.
- Detalle del pedido, rejilla de prepagos: columna «Origen»; en los automáticos concepto, cuenta e importe de solo lectura (el concepto
  también: es la clave con la que la API empareja los prepagos del PUT), ayuda «Cobro automático: es lo que hay en el banco y no se puede
  modificar.» en la fila y sin poder borrarlos (`CanUserDeleteRows` según el elegido; selección simple). Los puestos a mano, como siempre.
  El origen viaja tal cual en el PUT (también al clonar y al fusionar con el servidor). El 400 de la API, si llega, por el camino de error
  de siempre (`InterpretarRespuestaError`), con su texto.
- Tests: PedidoVentaTests (`PrepagoAutomaticoTests`), CanalesExternosTests (`CanalExternoPedidosPrestashopTiendasTests`).

### Tienda PrestaShop: ofertas N+M y portes del club en el carrito (NestoAPI#877 y #918, 09/12/26; inerte hasta que la tienda mande los códigos)
- Reglas de carrito nuevas, por PREFIJO y sin mirar mayúsculas: `OF-{Id}-…` (el que manda la tienda desde el 14/12/26; el antiguo `NM-{Id}-…` se sigue aceptando; oferta N+M de OfertasPermitidas; una fila por aplicación,
  la unidad regalada viene dentro de la cantidad de la línea) y `CLUBP_…` / `CLUBO_…` (portes condonados al 100 % / 50 % por el club
  Platino / Oro). Las filas de valor 0 no cuentan. Cualquier otro código sigue el camino de siempre (`AplicarDescuentoCupon`).
- LA REGLA (pura) `ReglaOfertasYClubTienda` (CanalesExternos): la tienda manda UNA FILA POR UNIDAD REGALADA (pedidos reales, 09/12/26);
  N+M = la ÚNICA línea de producto en la que CADA fila vale unidades enteras a su unit_price (ya con el reduction_percent de la clienta;
  sin IVA o con IVA, 0,01 € por unidad), regalo = la suma, y quedan unidades de pago; se pasan a regalo con la forma de la plantilla (`PasarUnidadesARegalo`:
  línea de pago y línea a precio 0 con el mismo `oferta`). Club = `DescuentoLinea` 1 o 0,5 en la línea de portes (62400003) con el texto
  «GASTOS DE TRANSPORTE - CLUB PLATINO (GRATIS)» / «… - CLUB ORO (50 %)», si la regla vale ese porcentaje de los portes. Lo aplicado se resta
  de total_discounts antes del cheque, el cupón y el reparto de siempre; si lo que queda es solo el redondeo de PHP (1 céntimo por fila
  aplicada, `SoloQuedaRedondeo`; club Oro 4,24 en la fila y 4,23 en el total) no se mete un TiCKET de 1 céntimo. El céntimo entre la
  base de Nesto y la de la tienda (7 × 5,8984 = 41,29 frente a 41,30) no se reparte, como hoy. Lo dudoso (ninguna línea o varias, importes distintos, dos ofertas en
  la misma línea, toda la línea de regalo, club sin portes o con otro importe, dos reglas del club) se importa como antes y deja «REVISAR
  OFERTA N+M: …» o «REVISAR CLUB: …» en los comentarios.
- Solo con las reglas leídas (`LeerReglasCarritoAsync`: tienda que canjea cheques o cupones y pedido con descuento). Tests:
  CanalesExternosTests (`ReglaOfertasYClubTiendaTests`, con la regresión de los pedidos sin estos códigos).
- Regalos de Ganavisiones (Carlos 16/12/26, módulo nestoganavisiones): `GANA-{producto de Nesto exacto}-{10 letras o números}`, UNA fila
  por unidad regalada; el producto se lee hasta el ÚLTIMO guion. Regla pura aparte `ReglaGanavisionesTienda` (núcleo común con la de ofertas:
  `NucleoReglasCarritoTienda`), que `ReglaOfertasYClubTienda.Decidir` llama ANTES de las ofertas: las N+M deciden sobre las unidades que
  quedan, así que en la misma línea pago + oferta + Ganavisión suman la cantidad de la tienda. La línea de regalo queda IGUAL que la de la
  plantilla de venta (`PlantillaVentaState`, «Añadir líneas de regalos») y TNV (`ConstructorPedidoCliente.ConstruirRegalo`): línea aparte de
  producto, al precio que el cliente vio en la tienda (novedad 1330, Carlos 17/12/26: «si hay factura al cliente, el precio que tiene que
  salir es el que vio en la tienda»): el de su línea, público o profesional según el cliente y en la base de las demás líneas; solo si llega
  a 0, el PVP de la ficha (`LeerFichaProductoAsync`, la misma llamada que el IVA, que también da el nombre). Total y prepago, igual; DescuentoLinea 1, DescuentoProducto 0, sin Aplicar Dto, oferta null, «NOMBRE (BONIFICADO)» recortado a 50; si son todas las unidades, la
  línea entera (`PasarUnidadesARegaloGanavision`). El valor de las filas se resta de total_discounts como el de las ofertas (y cuenta en
  `SoloQuedaRedondeo`); el reparto del resto (`AplicarDescuentoCupon`) no toca ni cuenta las líneas de regalo (si el porcentaje solo cuadra
  contando las unidades regaladas a su precio de la tienda, se reconoce igual y se aplica solo a las de pago). Lo que no casa (producto que
  no está o en varias líneas, más filas que unidades, importe distinto, GANA- sin esa forma) se importa como antes con «REVISAR GANAVISIÓN: …».
  Nesto no valida puntos: lo hace la API (ValidadorGanavisiones: BaseImponible 0 y sin oferta). Tests: `ReglaGanavisionesTiendaTests`.

### Amazon: impuesto que recauda Amazon fuera del prepago (caso 932434, novedad 1545, Carlos 03/12/26)
- En las líneas con `TaxCollection.Model` = `MarketplaceFacilitator` o `LowValueGoods` (los dos únicos valores del enum en FikaAmazonAPI
  1.9.23; Carlos 03/12/26: LowValueGoods se trata IGUAL) Amazon cobra y remite el impuesto del destino (Suiza, Reino Unido a veces):
  `ItemPrice`/`ShippingPrice` y el `OrderTotal` lo llevan, pero no nos lo paga. `ReglaImpuestoRecaudadoAmazon` (CanalesExternos):
  impuesto = suma en esas líneas de `ItemTax + ShippingTax − ShippingDiscountTax − PromotionDiscountTax` (la librería no trae GiftWrapTax).
- `GetLineas` ajusta el prepago a `ROUND((OrderTotal − impuesto) × cambio, 2)` con el total y el cambio guardados en `TransformarPedido`
  (`PedidoCanalExterno.TotalPedidoDivisa`/`CambioDivisasPedido`; idempotente) y añade al final del comentario
  «PREPAGO: 55,11 € (sin los 4,46 CHF de impuesto que recauda Amazon)», que explica por qué el prepago no es el «TOTAL PEDIDO»
  (sustituye a la línea «IVA recaudado por Amazon: …» de la primera versión: el único texto fiscal es el de la regla de abajo).
- IVA de cabecera y texto fiscal automáticos (`ReglaFiscalImpuestoRecaudadoAmazon`, Carlos 03/12/26: «Si podemos saber cuáles son, sí,
  prefiero que sea automático»): si alguna línea la recauda Amazon, `GetLineas` pone, ANTES de calcular las líneas, el IVA del país
  (`PaisISO`) y el texto al PRINCIPIO de los comentarios (delante de «FBA 406-…»). Copia lo que ponía Administración (Enrique) a mano:
  GB → «IM» + «…remitido a HMRC…»; CH → «EX» + «…autoridades suizas…»; NO → «EX» + «…autoridades noruegas… conforme a la legislación
  noruega.» (el final es supuesto); otro país → «EX» + texto genérico. **GB con «IM» es deliberado**: Carlos dudó (es el IVA de las
  importaciones con la base en el DUA) y rectificó el 03/12/26: «si lo están haciendo así será que lo controlan de alguna forma. No lo
  vamos a cambiar si está funcionando como lo hacen». La tabla está PENDIENTE de que Enrique la valide. Ampliar = una fila en `Paises`.
  Los pedidos que Amazon no recauda (Canarias «Operación exenta…», GB «El IVA de importación será liquidado… por el comprador») no se tocan.
- Líneas de esos pedidos: sin IVA como las de Reino Unido de siempre (`TransformarLineas(..., sinIva: true)`): base = lo que nos paga
  Amazon (= prepago) al 0 %. Tipo de línea según la cabecera (`TipoIvaLineaSinIva`): con «IM» (GB) «EX», como siempre; con «EX»
  (CH, NO, otros) **«G21»**, lo que se hacía a mano (22 pedidos en 2026): G21 + EX está en ParametrosIVA al 0 %, EX + EX NO existe y no
  se da de alta, y R10 + EX tampoco (los de IVA reducido también van con «G21»). El 03/12 se pusieron «EX» también con cabecera «EX» y
  la API daba 400 (novedad 1679, FBA 406-0486570-4824349 de Suiza; corregido el 14/12/26). Depende de que la API respete la cabecera
  «EX» (prepago `Origen = CANAL_EXTERNO`): si la cambiara por G21, las líneas G21 saldrían con un 21 % de más.
- ⚠️ La API (`ReglaIvaContacto`, pedido 929498, 28/10/26) sustituye al crear el IVA de cabecera por el de la ficha del contacto (G21 en
  el cliente de Amazon): el «IM»/«EX» que manda Nesto NO llega a la BD hasta que la API lo respete (propuesta: no sustituir cuando el
  pedido trae un prepago `Origen = CANAL_EXTERNO` y el IVA es «IM» o «EX»). El texto fiscal sí llega. Mientras, la cabecera la sigue
  corrigiendo Administración (probablemente por eso hay pedidos de GB con el texto y G21).
- `CanalesExternosPedidosViewModel.EsFba`: FBA por `PedidoCanalId` (o comentarios), porque el texto fiscal va delante de «FBA …».
- Tests: `ReglaImpuestoRecaudadoAmazonTests`, `ReglaFiscalImpuestoRecaudadoAmazonTests`.

### Amazon: diferencia de cambio al liquidar pedidos en otra divisa (Carlos 03/12/26) — enganchada el 03/12/26 (ver al final)
- Carlos: «lo que deberíamos hacer es un ajuste contra la cuenta de "cambios de divisa" cuando contabilizamos y vemos que el cambio de
  Amazon no coincide con el nuestro». El prepago se apunta en € al cambio del día del pedido (DEBE «Prepago Amazon.xx {OrderId}» en la
  440 del marketplace); la ventana de pagos (`CanalesExternosPagosViewModel.GenerarApuntesContables`) liquida cada pedido en € al cambio
  del pago (`detalle.Importe` HABER «Liq. Pago Pedido {OrderId}» y `detalle.Promociones` DEBE «Liq. Promociones {OrderId}»). Hasta hoy
  la diferencia se quedaba en la 440 del pedido (solo la diferencia banco/pago del asiento 1 iba a 668/768).
- `ReglaDiferenciaCambioAmazon.Calcular(monedaPago, detalles, prepagos)` (pura): por AmazonOrderId, diferencia = prepago − (Importe +
  Promociones). Solo si el pago no es en EUR, el pedido no tiene devoluciones en ese pago, se conoce su prepago y |diferencia| ≤ 3 % del
  prepago (`TOPE_PORCENTAJE`; si pasa no es cambio —liquidación parcial o en dos pagos— y se avisa). Cuentas en un solo sitio, las dos
  confirmadas por Carlos el 03/12/26: `CUENTA_DIFERENCIA_NEGATIVA_CAMBIO` 66800001 y `CUENTA_DIFERENCIA_POSITIVA_CAMBIO` 76800000 (las
  usa también el asiento 1). `GenerarApuntesContables(pago, ajustesCambio)`: por pedido, en el asiento 2, pérdida → HABER 440 / DEBE
  66800001; ganancia → DEBE 440 / HABER 76800000; concepto «Dif. cambio Pedido {OrderId}» (el cuadre por AmazonOrderId salda).
- ENGANCHADA (03/12/26): `ContabilizarPagoAsync` (lo llama `OnContabilizarPago`), solo con un pago que no es en EUR: ANTES de la
  confirmación pide `ICanalesExternosPagosService.BuscarPrepagosAmazon` (`POST api/Prepagos/CanalExterno/Buscar`, contrato en NestoAPI
  `docs/claude/prepagos.md`: `{ Empresa: "1", AmazonOrderIds }`, de 500 en 500 ids distintos sin «FBA »; si un trozo falla no se da nada por
  leído). `ReglaDiferenciaCambioAmazon.PrepagosAjustables` deja fuera, con su aviso, los `ConVariosPrepagos` (o `NumeroPrepagos` > 1) y los
  que tienen el prepago en otra cuenta que la del pago; `Calcular` (con esos `excluidos`, sin repetir aviso) avisa de los no encontrados y
  de los que pasan del 3 %. La confirmación (`TextoConfirmacion`) dice cuántos pedidos se ajustan, el total de diferencias negativas
  (66800001) y positivas (76800000) y los avisos (15 a la vista, «y N más»); el resumen final, lo apuntado. Con 404 (API sin el endpoint),
  403 (no es Administración, Dirección o Informática) o cualquier error: `PrepagosAmazonLeidos.Leidos` = false con el motivo, se contabiliza
  como antes SIN ajuste y se dice en la confirmación y en el resumen. Tras contabilizar se relee la lista con `RecargarPagosTrasContabilizar`
  (en los tests, nada: no se llama a Amazon).
- Tests: `ReglaDiferenciaCambioAmazonTests`, `DiferenciaCambioContabilizarPagoTests` (servicio, regla y ViewModel).

### Selector de clientes sin resultados y alta desde el pedido nuevo (sugerencia 1538, 01/12/26)
- `SelectorClienteViewModel`: sin resultados (lista vacía o error de la búsqueda) → `TextoNoEncontrado` («No se ha encontrado ningún
  cliente con «X».») y se vacían los `FiltrosPuestos` (la «píldora» parecía un cliente elegido). Indicador `cargando` en todo
  `cargarCliente`. Constructor con `IServicioNavegacion`/`IMessenger` opcionales.
- `SelectorCliente.OfrecerAltaCliente` (False por defecto; hoy solo el selector del pedido nuevo de `DetallePedidoView`): «Dar de alta
  un cliente nuevo» → `CrearClienteView` con `AltaClienteDesdeBusqueda.Parametros` (9 cifras → `telefonoAltaParameter`; con @ →
  `correoAltaParameter`; si no, `nombreAltaParameter`; un número que no es teléfono no se pasa). `CrearClienteViewModel.AlLlegar`
  solo rellena campos vacíos y no si es una modificación. Al llegar `ClienteCreadoMensaje` (solo si se pidió el alta desde ese selector),
  el control pone Cliente/Contacto si es la misma empresa y sigue habilitado. El menú «Crear Cliente» no tiene permiso: lo ve todo el mundo.

### Selector de clientes: sin clientes anulados donde la pantalla lo diga (Carlos 28/12/26)
- `SelectorCliente.PermitirClientesNulos` (True por defecto: todo como siempre). Con False, un cliente con estado negativo no se elige: no sale
  en la lista y, al teclear su número (o si lo pone la pantalla por binding, o al pasar a un contacto anulado), se dice de usted
  (`TextoClienteNuloRechazado`) y se queda SIN cliente, tampoco el que hubiera antes. Sin excepciones. Hoy solo en Cobros de Cajas (`CobrosCajaView`).
- `CajasViewModel` no contabiliza ningún cobro si la ficha elegida está anulada (devolver dinero, sí) y sin cliente vacía la lista de deudas. La
  API lo rechaza igual (`ReglaCobroClienteAnulado`): si la ficha debe algo, se recupera, se cobra y se vuelve a anular.
- Tests: `SelectorClienteNulosTests` y `CajasClienteAnuladoTests`.

### Remesas: riesgo de devolución y «Qué hacer» con cada recibo (NestoAPI#896, Carlos 01/12/26)
- Quién ve el riesgo lo decide SOLO la API (`GET api/Remesas/ModeloImpagados/Candidatos`): con 403/503/error, `RemesasService.LeerRiesgoCandidatos`
  devuelve Nothing y la pestaña Cartera viva queda como siempre, sin aviso. Nesto no mira grupos: para que lo vea Administración basta la API.
- Campos aditivos (con una API anterior no vienen y no se enseña nada nuevo): por efecto `Accion` (Llamar/WhatsApp/Correo), `TextoAccion`,
  `MotivoAccion`, `ImporteEnRiesgo`; `Total.Llamadas/WhatsApps/ImporteEnRiesgoLlamadas`; `Umbrales` (LlamarDesde, WhatsAppDesde, ImporteGrande,
  LlamarImporteGrandeDesde). `RiesgoImpagosRemesa.Casar` los pasa a `EfectoCandidatoModel` (`OrdenAccion` 3/2/1/0 para ordenar).
- Rejilla: columnas «Qué hacer» (icono Segoe MDL2 + texto; rojo suave llamar, ámbar WhatsApp; motivo en pequeño y en el tooltip; ordena por
  urgencia) y «En riesgo» (importe), visibles con `HayAcciones` / `HayImporteEnRiesgo`. Línea `ResumenAcciones` bajo el resumen del riesgo
  («Esta remesa: N llamadas (X € en riesgo), M WhatsApp. Devoluciones esperadas: D.»), calculada sobre lo SELECCIONADO como el resto del riesgo
  (si tras llamar se saca un recibo, deja de contar); su tooltip y el de la cabecera (`AyudaAcciones`) llevan los límites de `Umbrales`, sin
  copiarlos a mano.
- Globo: `Remesas.xaml` lleva `Globo.Pantalla="Remesas"` (el tipo no acaba en «View») y el ancla `Remesas.QueHacer` en esa línea (una columna
  no puede llevar ancla); el globo espera a que la línea se vea. Fila en NestoAPI `Scripts/Novedades_1_10_71_0_Globos.sql`.
- Tests: ViewModels.Tests (`RiesgoImpagosRemesaTests`, región «Qué hacer»), ControlesUsuario.Tests (`GlobosTests`).

### Remesas › Impagados: cómo se avisó al cliente antes de girar (Nesto#666, Carlos 18/12/26)
- La rejilla de detalle de la pestaña Impagados lleva las columnas «Aviso» (Correo estándar / Correo / WhatsApp / Llamada) y «Nota», con un
  tooltip que lista todas las gestiones (fecha, canal, quién, resultado y nota). Todo lo decide la API (`Aviso` aditivo en
  `GET api/Remesas/Impagados/Movimientos`, regla en NestoAPI `docs/claude/facturacion-contabilidad.md`, «Impagados: cómo se avisó…»): sin
  gestión apuntada = «Correo estándar»; si hay varias manda la llamada, luego el WhatsApp.
- `MovimientoRemesaModel.Aviso` (`AvisoImpagadoModel`) y los calculados `TextoAviso`, `NotaAviso`, `DetalleAviso` ([JsonIgnore]). Con una API
  anterior (sin `Aviso`), columnas vacías y sin tooltip. Tests: ViewModels.Tests `RemesasViewModelTests`, región «Aviso de cada impagado».

### Rapports: pestaña «Cupones» con los cupones de evento sin gastar (sugerencia 1539, Paloma, OK de Carlos 01/12/26)
- Tercera pestaña del panel de abajo de «Lista de Rapports», calcada de «Cheques regalo»: `GET api/Cupones/Resumen` y `GET api/Cupones/Pendientes`
  (sin `desde` ni `origen`: todos; contrato en NestoAPI `docs/claude/eventos-cupones.md`, «Cupones pendientes por vendedor»). Permisos: los decide la API.
- `RapportService.CargarResumenCupones` / `CargarCuponesPendientes` devuelven Nothing con 403, 404 (API anterior: `api/Cupones/{codigo}` contesta 404)
  o error; el ViewModel deja la pestaña vacía con `TextoAvisoCupones` («Los cupones no están disponibles en este momento.»), sin ventana de error.
- A diferencia del cheque la pestaña sale siempre; carga perezosa: resumen y pendientes la primera vez que se abre (`MostrandoCupones`), y luego al
  cambiar de vendedor (desplegable o fila del resumen, el total no) y al volver a la pantalla. Modelos en `Models/CuponesEstadistica.vb`
  (`CuponPendiente.TextoVigencia`, `CaducaPronto` ≤ 7 días con fondo suave, el que `AunNoVale` atenuado con «Vale desde el dd/MM»).
- Llamar / WhatsApp crean el rapport como en los cheques (`WhatsAppClienteAsync` común); `TextosContactoCliente.UltimoContacto` común a los dos.
- Tests: RapportsTests `CuponesRapportsTests` (ViewModel y servicio: normal, vacío, 403/404/500).

### Almacenes ficticios: consulta y meter/sacar contra el almacén propio (Nesto#651, gemela de NestoAPI#894, 01/12/26)
- Para dejar «Altas y bajas de almacén ficticio» de Nesto viejo (capar esa pantalla cuando esto esté en producción). Contrato en NestoAPI
  `docs/claude/inventario-stock.md` («Almacenes ficticios de vendedores»).
- Dónde: Productos › Almacén › «Almacenes ficticios» (cinta) y menú lateral Almacén y envíos › Almacén. El botón no tiene permiso: la API decide
  qué almacenes ve cada uno (cada vendedor el suyo, el jefe de equipo los de su equipo, Almacén/Tiendas/Dirección/Informática todos).
  Módulo Producto: `AlmacenesFicticiosView` + `AlmacenesFicticiosViewModel`, `IServicioAlmacenesFicticios` (errores como
  `AlmacenesFicticiosApiException` con el `message` de {error:{code,message}} SIN el código delante y `Estado`; `HaCambiado` = 409).
- Nesto NO repite la regla: «Entregar» (propio → ficticio) y «Recoger» (ficticio → propio) se habilitan con `PuedeTraspasar` y van contra
  `AlmacenContra`; si no puede, `MotivoNoPuedeTraspasar` en la ayuda y al lado. Consultar (existencias con buscador) siempre que la API deje.
- Líneas: referencia o código de barras con `IServicioProducto.BuscarProducto` (el de ProductoBehavior) y, si el código es de varios,
  `ElectorProductoCodigoBarras` (Nesto#647); la casilla acepta el escáner remoto; el mismo producto suma. Con líneas no se cambia de almacén.
- «Comprobar» = `ensayo=true` sin Clave: huecos propuestos (al entregar contra ALG, columnas Pasillo/Fila/Columna editables; «1» → «001»),
  «Pend. ubicar» y «Lo que quedará». Tocar cantidad, hueco o comentario invalida el ensayo. «Confirmar» (con confirmación) solo con un ensayo
  vigente: manda los huecos vistos y una `Clave` (guid) creada en el ensayo; `EstaOcupado` antes de preguntar (doble clic) y, si falla la red,
  el reintento lleva la MISMA clave. Hecho: «Hecho el traspaso N.» + `Mensaje` de la API (lo pendiente de ubicar), «Lo que queda en X» y
  existencias releídas. 409: se releen las existencias, el ensayo deja de valer y se pide comprobar otra vez (clave nueva).
- Tests: Producto.Tests `AlmacenesFicticiosTests.cs` (servicio y ViewModel: lista, existencias, sin permiso, 400/403/404/409, doble clic).
- Novedad 1675 (14/12/26): añadir o quitar líneas avisa a TODOS los comandos (`Notificar()` en `Lineas.CollectionChanged`); antes
  «Comprobar» se quedaba apagado con la primera línea. En los tests de botones, mirar el valor en el último `CanExecuteChanged`, no
  `CanExecute` a secas (calcula al momento y pasaría sin el aviso).

### Unidades incompletas y «Sacar una pieza» (Nesto#653, gemela de NestoAPI#902, 01/12/26)
- Sacar una pieza de un producto (el cable 43415 de un Depiblend 40252) sin que sea un inventario: la unidad pasa al almacén de incompletos
  (INC) y deja de contar como disponible. Contrato en NestoAPI `docs/claude/inventario-stock.md` («Productos incompletos»).
- Dónde: Productos › Almacén › «Unidades incompletas» (cinta) y menú lateral Almacén y envíos › Almacén. Botón para Almacén, Compras, Tiendas,
  Dirección e Informática (`ProductosIncompletosViewModel.PuedeUsarProductosIncompletos`); qué ve y qué puede hacer cada uno lo dice la API
  (Compras solo consulta, las tiendas lo suyo): Nesto no repite permisos ni validaciones y enseña sus mensajes tal cual.
  Módulo Producto: `ProductosIncompletosView` + `ProductosIncompletosViewModel`, `IServicioProductosIncompletos` (errores como
  `ProductosIncompletosApiException`, `HaCambiado` = 409).
- Listado: «Solo las vivas», almacén y producto; columnas producto, nº de serie, «Le falta» (pieza y cantidad), días, pedido, valor PVP, dónde,
  estado; total de unidades y valor inmovilizado. Sobre una ficha viva: «Completar» (hueco de la PIEZA, opcional y solo en Algete),
  «Dar de baja» (motivo) — los dos con «Comprobar» (ensayo) y «Confirmar» — y «Reimprimir etiqueta».
- «Sacar una pieza»: almacén (las tiendas, el suyo por AlmacénPedidoVta), donante por referencia o código de barras (Intro: lo busca y
  propone `PiezasSacadas`), nº de serie, hueco del donante (Algete, opcional), pieza (cualquiera), cantidad, pedido, dónde se deja
  (HuecoDestino) y comentario. «Comprobar» sin Clave; «Confirmar» con la Clave creada en el ensayo (doble clic o reintento tras fallo de red
  = la misma ficha); tocar cualquier campo invalida el ensayo. Hecho: «Hecha la ficha N (INCN).» + `Mensaje` + `Etiqueta.Mensaje`.
- Campana `ProductoIncompleto` (a Compras): abre la ventana con `Datos.id` elegido (si no entra en los filtros, la lee sola con GET {id}).
- Tests: Producto.Tests `ProductosIncompletosTests.cs` (servicio y ViewModel: normal, sin permiso, 409, doble clic, reintento con la misma
  clave); ControlesUsuario.Tests `ParametrosProductoIncompleto`.

### Recibir reposición: producto de otra reposición, «¿lo cuento en esa?» (NestoAPI#645 corte 2, decisión de Carlos 15/10/26; 01/12/26)
- Contrato en NestoAPI `docs/claude/reposiciones-festivos.md`. La respuesta del POST …/Lecturas trae `OtraReposicion` (aditivo: una API
  anterior no lo manda y la pantalla queda como siempre; el producto ajeno es «no venía» y diferencia al terminar).
- `RecibirReposicionViewModel`: los avisos van a una cola (`_avisosOtra`, sin repetir el mismo `IdCliente`) y se enseña el más antiguo en
  una BANDA de la propia pantalla (Border sobre `Mensaje`, como «Sin etiqueta»), NUNCA un diálogo: el lector sigue leyendo y los botones son
  `Focusable="False"`. Varios seguidos: «(y N avisos más después de este)». Los avisos son de la reposición abierta: al cambiar de
  `Seleccionada` (o al terminar) se quitan.
- «Contarlo en la {Documento}» (`ContarEnLaOtraCommand`) → `ServicioRecepcionReposiciones.MoverLectura` (POST …/Lecturas/Mover con el
  `IdCliente` del aviso): espera a que lo leído llegue al servidor, enseña el `Texto` (también el de un reintento, `Movida` false), pinta
  `Lecturas` y quita la línea «no venía» que se queda a cero. Con error, el mensaje de la API tal cual y el aviso se queda. Doble clic:
  `MoviendoLectura` desactiva los dos botones. «Dejarlo en esta» (`DejarEnEstaCommand`) solo quita el aviso.
- No toca la etiqueta por bulto ni la lectura obligatoria: cada reposición sigue exigiendo la suya al terminar.
- Tests: Producto.Tests `RecibirReposicionOtraReposicionTests.cs`; Infrastructure.Tests `RecepcionReposicionesServicioTests` (región #645).

### Reimprimir las etiquetas de bulto en otra impresora y un solo bulto (novedades 1535, 1581 y 1583; NestoAPI d0aa9db7, 03/12/26)
- Contrato en NestoAPI `docs/claude/reposiciones-festivos.md`: POST …/{n}/Bultos/Reimprimir con cuerpo OPCIONAL {Bulto?, Impresora?} (200 con
  `Mensaje`; 400/404/502 con su texto) y GET api/Reposiciones/Bultos/Impresoras.
- «Enviar reposición» (`EnviarReposicionViewModel`): debajo del cuadro «Reimprimir etiquetas de bulto de la reposición nº» sale «en la
  impresora» (desplegable, por defecto la suya; si ninguna es la suya, «La de su usuario») y «solo el bulto nº» (vacío: todos; se vacía al
  cambiar de número). Vale para los TRES «Reimprimir»: el del número, «Reimprimir bultos» de las enviadas y «Reimprimir etiquetas» tras un
  502 (también su reintento). La puntual es la misma pantalla: tras mandarla propone su número, no tiene otro acceso.
- Sin elegir nada (la suya y todos) se llama a `ReimprimirBultos(empresa, traspaso)` SIN cuerpo, como siempre. Con una API anterior (el GET
  de impresoras da 404 o falla: `LeerImpresorasBultos` → null) no se ve la fila y todo va como antes.
- El `Mensaje` de la API se enseña tal cual (`TextoMensajeApi`); sin él, los textos de antes. Con un bulto elegido, el 404 enseña el texto de
  la API («no tiene el bulto 4: tiene 3 bultos»), no el genérico.
- Tests: Producto.Tests `EnviarReposicionReimprimirOtraImpresoraTests.cs`; Infrastructure.Tests `EnvioReposicionesServicioTests` (región 03/12/26).

### Ofertas de producto: «Acumulable con precio especial» (Nesto#506, gemela de NestoAPI#589 corte 2, 01/12/26)
- Contrato en NestoAPI `docs/claude/precios-campanas.md` (viñeta «La casilla por la API»). Campo JSON `AcumulaPrecioEspecial` en
  `api/OfertasPermitidasProducto` (GET/POST/PUT). `OfertaProductoModel.AcumulaPrecioEspecial` es `bool`: si una API anterior no lo manda,
  false; al guardar viaja SIEMPRE true/false (en el PUT un null es «no tocar» y la casilla no se apagaría).
- Pestaña «Ofertas de Producto» de `OfertasCombinadasView`: columna-casilla tras «Denegar» (la rejilla es lista y edición a la vez).
  `OfertaProductoWrapper`: marcar `Denegar` la desmarca y `PuedeAcumularPrecioEspecial` (= !Denegar) la desactiva; con Denegar no se
  puede volver a marcar. Si aun así llega el 400 de la API, `ShowError` con el mensaje tal cual.
- Al guardar marcada y sin «Hasta»: `ShowConfirmationAnswer` con `AVISO_ACUMULABLE_SIN_FECHA_FIN` (recordatorio, se puede guardar igual).
- Sin aviso de «acumulable de familia»: esta pestaña solo tiene ofertas de producto (Producto obligatorio) y la pestaña «Ofertas por
  Familia» no lleva la casilla (la API solo la lee en ofertas propias del producto).
- Tests: OfertasCombinadasTests `OfertasProductoViewModelTests` (región Nesto#506).

### Tablero de KPI: gráfico de la evolución y mediana del resto (NestoAPI#914, Carlos 03/12/26)
- Panel derecho de `TableroKpiView`, encima de la tabla de semanas (que sigue siendo el detalle): `GraficoEvolucionKpi` (Views, un `Canvas`
  que solo pinta) con `SerieEvolucion` del ViewModel. Línea de la fila (cerradas de la más antigua a la más nueva, detrás las provisionales
  con punto hueco gris y tramo discontinuo), punto del color de su nota (mismas familias de color que `EstiloNota`), bandas de los umbrales
  al fondo según el sentido (menos es mejor: lo bueno abajo), huecos en las semanas sin valor y ToolTip por punto.
- Mediana del resto (`MedianaResto`/`DuenosResto` en cada semana cerrada y provisional de GET api/Calidad/Tablero/{kpi}/Semanas; aditivo,
  con una API anterior null/0 y no se pinta): segunda línea gris discontinua con puntos pequeños, entra en la escala; leyenda bajo el
  gráfico y columna «Mediana del resto» en las tablas.
- El cálculo (escala redonda con aire, marcas, posiciones 0..1, tramos, bandas) es puro: `GeometriaGraficoEvolucion` en
  `Models/GraficoEvolucionKpi.cs`. Tests: CajasTests `GraficoEvolucionKpiTests`.

### Pedidos con la fecha en riesgo: «Solo mis pedidos» en los avisos (sugerencia 1585, Alberto Sancho, gemela de NestoAPI fedd8a4b, 03/12/26)
- Segundo desplegable al lado del de «Avisos» (canal) en `PedidosPromesaRiesgoView`: `Alcance` (`Todos` = también los del equipo | `SoloMios`
  = los que lleva o grabó), opciones y textos de la API (`AvisosPromesaRiesgo.Alcance/TextoAlcance/OpcionesAlcance`, aditivos en GET
  api/PedidosVenta/PromesaEnRiesgo/Avisos). Con una API anterior no trae opciones: `HayAlcance` = false y el desplegable no se enseña.
- Se guarda al cambiar con `IServicioPedidosPromesaRiesgo.GuardarAlcance`, que manda SOLO `{ Alcance }` (la API no toca el canal); el canal
  sigue mandando solo `{ Valor }`. Si falla: mensaje de usted y los dos desplegables vuelven a lo que había, sin volver a guardar.
  La ventana no cambia: enseña siempre todos los que le tocan. Tests: Infrastructure.Tests `PedidosPromesaRiesgoServicioTests` y ClienteTests
  `PedidosPromesaRiesgoViewModelTests` (los `_1585`).

### Cobro con tarjeta: la ficha solo con empresa, cliente y contacto (sugerencia 1554; ELMAH 03/12/26)
- `PedidoVentaService.LeerContactoCobroTarjeta` y `DetallePedidoViewModel.RellenarContactoCobroTarjetaAsync` no llaman a
  `Clientes/GetClienteCrear` si empresa, cliente o contacto están vacíos o en blanco (pedido nuevo aún sin contacto: «No existe el cliente
  1/41223/»): sin datos, como con cualquier respuesta que no sea 200. Al tener contacto se pregunta. Tests: PedidoVentaTests
  `ContactoCobroTarjetaDetalleTests` y `ContactoCobroTarjetaServicioTests`.

### Detalle del pedido: el doble clic del IVA devuelve el IVA de verdad (Carlos 03/12/26)
- `cmdCambiarIva` quita el IVA y, otra vez, pone `ivaOriginal` = `CalcularIvaOriginal`: el primero no vacío (con Trim) del IVA del
  pedido al cargarlo (`_ivaPedidoAlCargar`), el de la dirección de entrega/contacto (`DireccionEntregaSeleccionada.iva`, la fuente del
  pedido nuevo; al cargar, solo si es la del contacto del pedido) y G21. Se recalcula al cambiar la dirección (manda el del pedido si
  lo traía). Antes: pedido nuevo siempre G21 aunque la ficha dijera R52, y con "" o espacios no se podía volver a poner (miraba IsNothing).
- `pedido.iva` no se toca al cargar ni tras guardar (`AdoptarPedidoGuardadoSiLoHay`): sin falso «el pedido ha cambiado» (la foto y la
  fusión comparan con Trim). Tests: PedidoVentaTests `IvaDobleClicDetalleTests`.

### Agencias › Incidentados: «Cambiar decisión…» también aquí (Carlos 03/12/26)
- Caso: David apuntó «Reenviar» en cinco incidentados sin la devolución solicitada (no salían en Devueltos) y Aida no podía deshacerlo.
- Botón «Cambiar decisión…» en la franja «Cuando llegue:» y en el menú contextual de la rejilla (`CambiarDecisionIncidentadoCommand`,
  visible con `PuedeCambiarDecisionIncidentado`): solo si el incidentado tiene decisión apuntada (no `SinDecidir`) y la API trae
  `PuedeCambiarDecision` en `GET api/EnviosAgencias/Incidentados/Decisiones` (la misma regla que en Devueltos). El paso es el mismo
  (`CambiarDecisionEnvio` → `DecisorEnviosDevueltos.CambiarDecision`: diálogo, `POST …/{id}/CambiarDecision`, 403/409 con su texto) y
  recarga Incidentados dejando seleccionado el mismo envío. Tests: ViewModels.Tests `AgenciasViewModelIncidentadosVuelveTests`.

### Agencias › Devueltos: el reenvío de GLS no saca pegatina al volver la caja (incidencia 1680, 14/12/26)
- Caso: «Ya está aquí» de un devuelto de GLS con «Reenviar» sacaba una pegatina del reenvío, pero este seguía en Pendientes (GLS se
  tramita al cerrar la ruta y entonces sale la buena): dos pegatinas. La sacaba la API: Nesto pedía `imprimirEtiqueta=true` y, con
  `Agencias:GlsTramitarPorApi` encendido, `EtiquetaDelReenvio` imprime la de GLS en el servidor (sin tramitarla). Nesto no imprimía nada.
- «Ya está aquí» y la caja de lectura ya no piden la etiqueta si el envío es de GLS (agencias 1 y 5; el reenvío va con la agencia del
  original): `PedirEtiquetaAlVolver`; en la lectura, la agencia sale de la fila de Devueltos que casa por número o código de barras
  (`AgenciaDelDevueltoLeido`; sin casar, como antes). Con un reenvío de GLS o con `EtiquetaEnNesto` (`ReenvioQuedaEnPendientes`) se
  avisa «La caja del envío N ha vuelto. El reenvío M (GLS, B bultos) queda en Pendientes: su etiqueta saldrá al tramitarlo.» y se deja
  seleccionado en Pendientes. CTT, Innovatrans y reparto propio, como antes (la API tramita e imprime; `QueHacer`/`MotivoSinEtiqueta`
  igual). Pendiente en la API: quien siga pidiendo `ImprimirEtiqueta=true` (Ariadna, según la doc de la API) sigue sacando la pegatina
  de GLS; el arreglo completo es que la API no la imprima. Tests: ViewModels.Tests
  `AgenciasViewModelEtiquetaReenvioTests` (Incidencia1680_*).

### Ofertas y descuentos: «Solo activas» manda en todas las pestañas, también en Campañas (Carlos 03/12/26)
- Caso: Carlos desmarcó «Solo activas» para consultar el Black Friday 2026 ya caducado y la pestaña Campañas no lo enseñaba (tenía su
  propia casilla «Ver también las caducadas», igual que «Ofertas de Producto»). Las dos casillas interiores se quitan: una sola fuente.
- Campañas y Ofertas de Producto piden `incluirCaducadas = !SoloActivas` (la API manda las futuras siempre) y, con «Solo activas»
  marcada, se quedan solo con lo vigente hoy (`EstaVigente`, como «Ofertas por Familia»): ni caducadas ni futuras. Desmarcada, todo,
  y lo no vigente en gris con la columna «Vigente».
- Con «Solo activas» marcada y una campaña elegida en el desplegable (que lista TODAS, de `GetNombresDeCampana`), `TextoDelFiltro` dice
  cuántas filas no vigentes no se ven (`Filas - Vigentes`). Cerrar/Borrar van por nombre en la API y alcanzan a todas sus filas.
- Tests: OfertasCombinadasTests `CampanasViewModelTests` (región «Solo activas»), `OfertasProductoViewModelTests`, `OfertasCombinadasViewModelTests`.

### Canales externos › ficha de tienda: el aviso de la API y el 409 al añadir (incidencia 1586, Laura; NestoAPI 3dc0f49b, 03/12/26)
- Caso: Laura rellenó los cursos 90079 y 90080, pulsó actualizar, Nesto dijo «actualizado» y nunca llegaron a PrestaShop: la API guardaba
  la ficha, la puerta de publicación los rechazaba y lo decía en `Aviso` del PUT/POST de `api/PrestashopProductos`, que Nesto ignoraba.
- `CanalesExternosProductosService.SaveProductoAsync` devuelve ahora ese `Aviso` (null si no viene, vacío o la respuesta no es JSON:
  `LeerAviso`) y `AddProductoAsync` lo deja en `ProductoCanalExterno.Aviso` ([JsonIgnore], no se manda en el PUT).
  `ICanalExternoProductos.ActualizarProducto` devuelve el aviso del canal (Miravia, null).
- Actualizar / Guardar cambios / Añadir con aviso: ventana «Atención: revise la tienda» con el texto de la API, nunca «actualizado» ni
  «guardado correctamente»; con varios canales, «canal: aviso» y «Sí se ha actualizado en: …» para el resto.
- Añadir con 409: `ProductoYaEnListaTiendaException`; el ViewModel abre su ficha (`GetProductoAsync`) y lo dice; si no puede leerla,
  «El producto N ya está en la lista de la tienda. Escríbalo en «Buscar» y pulse Intro para abrir su ficha.». Otro error sin cuerpo
  dice el código de estado.
- Tests: CanalesExternosTests `CanalesExternosProductosServiceTests` y `CanalesExternosProductosViewModelTests` (región incidencia 1586).

### Regalo de bienvenida en el primer pedido de cada cliente (gemela de NestoAPI#912, Carlos 03/12/26)
- Contrato en NestoAPI `docs/claude/pedidos-venta.md` («Regalo de bienvenida…»): `GET api/PedidosVenta/RegaloPrimerPedido` → 200 con la
  línea o 204. Es una PROPUESTA: la API no la añade al guardar. Un solo cliente para los dos sitios: `IServicioRegaloPrimerPedido`
  (Infrastructure, sin reintentos y 8 s; 204, 404 de API anterior, error o tiempo agotado = null, sin avisos) y el «una vez por cliente»
  común `PropuestaRegaloPrimerPedido` + textos en `ReglasRegaloPrimerPedido` (Infrastructure/Models/RegaloPrimerPedido.cs).
- Plantilla (`PlantillaVentaViewModel.RegaloPrimerPedido.vb`): solo desde `SeleccionarElCliente` (pedido nuevo), y DESPUÉS de cargar la
  plantilla del cliente (si no, la lista nueva la borraría). No al modificar con la plantilla ni al cargar un borrador (van por
  `SeleccionarClienteParaBorradorAsync`), ni con `NumeroPedidoEnEdicion` o «presupuesto» ya marcado. La línea entra por
  `cmdActualizarProductosPedido` (precio, stock y sustituciones como una tecleada) con 1 u., 100 % y `motivoDescuento` = motivo;
  `esRegaloBienvenida` hace que el recálculo de CargarPrecio le conserve el motivo y no le baje el descuento (si lo baja el vendedor,
  manda el vendedor). Quitada (cantidad 0) no vuelve: solo se pregunta al elegir OTRO cliente (entonces se quita la del anterior).
  Frase en la cabecera del cliente (`TextoRegaloBienvenida`) y, sin stock, `AvisoStock` de la API en naranja ahí y bajo el % Dto.
- Detalle (`DetallePedidoViewModel.RegaloPrimerPedido.vb`): solo con `pedido.numero = 0`, al poner el pedido y al cambiar
  `pedido.cliente`; otro pedido en pantalla reinicia. Línea con 1 u., `DescuentoProducto` 1 y `MotivoDescuento` (almacén, forma de
  venta y fecha de las demás líneas o del usuario); aviso con «Quitar el regalo» encima del de cheque regalo; borrarla en la rejilla
  también vale. Sin stock: el aviso de la API en el aviso y bajo «Descuento Producto».
- El presupuesto se marca al final de la plantilla: si se marca después de proponerlo, la línea se queda (el vendedor la puede quitar).
- Tests: Infrastructure.Tests `RegaloPrimerPedidoTests`, PlantillaVentaTests `RegaloPrimerPedidoPlantillaTests`, PedidoVentaTests
  `RegaloPrimerPedidoDetalleTests`.

### Eventos: pestañas «En curso» y «Pasados» (sugerencia 1617, OK de Carlos 09/12/26)
- Solo en Nesto, sin cambiar la API: `MantenimientoEventosViewModel` sigue leyendo todos (`LeerEventos(false)`) y los reparte con la regla
  pura `Models/ReglasPestanasEventos.cs`: pasado = `Fecha.Date < hoy` (el de hoy sigue «En curso» todo el día; el evento solo tiene una
  fecha, la API no da fecha de fin). «En curso» del más cercano al más lejano, «Pasados» del más reciente al más antiguo. «Activo» (la
  casilla, que es lo que filtra `soloActivos` en la API) no cuenta: un desactivado sale por su fecha, en gris.
- `Eventos` = todos; la rejilla enseña `EventosVisibles` según `PestanaSeleccionada` (por defecto 0, «En curso»); cabeceras con el número.
  Elegir desde el código uno de la otra pestaña (al recargar o al guardar) cambia de pestaña; cambiar de pestaña deja sin seleccionado si
  no está en ella. La ficha e inscritos de abajo son los mismos para las dos.
- Tests: ClienteTests `EventosPestanasEnCursoPasadosTests`.

### Cuadre de banco: «Pago de publicidad de Meta» en PayPal (gemela de NestoAPI `GET api/Bancos/PagoMetaPendiente`, Carlos 09/12/26)
- `ReglaPagoMeta` (Cajas/Models/ReglasContabilizacion), LA PRIMERA de `BancosViewModel._reglasContabilizacion`. Reconoce SOLO por el texto
  (sin llamar a la API): un movimiento de banco, ninguno de contabilidad, de PayPal (`ConceptoPropio` «PPA»), cargo (clave «1», importe < 0),
  no la fila de comisión («17»), con `paypal-ads-ireland1@fb.com` o «Meta Platforms» en los registros de concepto (juntos y sin espacios,
  sin mayúsculas). `ReglaPaypal` ya no toma ese cargo por la comisión de una venta.
- Al pulsar, `IBancosService.LeerPagoMetaPendiente(importe, fecha)` y la línea es la de `ReglaPagoProveedor.CrearLineaPago` (extraída, sin
  cambios): PAGO al proveedor 1252, `N/Pago S/Fra.{FBADS…} - {Documento}`, Liquidado = NumeroOrden, Debe = cargo, contra el banco.
  Sin factura, dudosa o con la API caída: excepción con el mensaje de usted (la enseña `OnContabilizarApunte`) y nada contabilizado.
- Tests: CajasTests `ReglaPagoMetaTests` (también orden de reglas y regresión de `ReglaPaypal`/`ReglaPagoProveedor`).

### Cuadre de banco: extracto del proveedor por la regla «Pago a proveedor» (Carlos 30/12/26)
- `ExtractoProveedorCuadre` (Cajas/ViewModels, `BancosViewModel.ExtractoProveedor`) es EL panel, con dos disparadores: el apunte de
  contabilidad seleccionado (las líneas de proveedor de SU ASIENTO, lo de siempre) y la regla que ha encontrado al proveedor del apunte del
  banco (sus movimientos PENDIENTES, `IServicioExtractoProveedor.LeerPendientes`, el de «Extracto de proveedor»). Manda lo último
  seleccionado; si no lleva a ningún proveedor, se ve lo otro. Mismo proveedor seguido = no se relee; tras contabilizar o recargar, sí.
- La regla dice el proveedor con `IReglaIdentificaProveedor` (parámetro `out`: sin estado, puede haber dos evaluaciones a la vez). Hoy solo
  `ReglaPagoProveedor`; otra regla que lo encuentre en `EsContabilizable` solo tiene que implementarla. Los fallos, en el propio panel.
- El extracto de cliente pasa a su propia fila (antes compartía celda con el de proveedor). Tests: CajasTests `ExtractoProveedorCuadreTests`.

### Pedido que se queda sin líneas al modificarlo (gemela de NestoAPI#538, Carlos 11/12/26)
- Contrato: el PUT api/PedidosVenta que deja el pedido sin ninguna línea (sin contar portes ni comisión de reembolso automáticos) da 409
  `PEDIDO_SIN_LINEAS` con `error.details = { puedeBorrarse, motivo }` y no guarda nada; repetido con `SiQuedaSinLineas = "Borrar"` la API lo
  borra por el camino del borrado normal y contesta con `PedidoBorrado = true` (o 409 `PEDIDO_NO_SE_PUEDE_BORRAR`).
- `PedidoSinLineasException` (Nesto.Models, mismo patrón que `InscripcionesEventoAnularException`; los dos códigos llegan como ella, el de
  no se puede borrar con `PuedeBorrarse` = false) y su `GuardarPreguntando`, el eslabón más interior de `GuardadoPedidoConAvisos` (que vacía
  `SiQuedaSinLineas` al empezar cada guardado: tras el Sí, un 409 de inscripciones no vuelve a preguntar por el borrado). Pregunta
  «El pedido se queda sin líneas. ¿Quiere borrarlo?»; No → `GuardadoCanceladoPorPedidoSinLineasException` (hereda de la de fecha de
  entrega: se sigue editando sin más mensajes). Sin `puedeBorrarse`, el mensaje de la API (con el motivo debajo si no lo lleva).
- `PedidoVentaDTO.SiQuedaSinLineas` (solo viaja con valor) y `PedidoBorradoEnServidor` (JsonIgnore, lo pone `modificarPedido` con
  `RespuestaModificacionPedidoModel.PedidoBorrado`). Detalle (`ModificarPedidoAsync` y el guardado antes de albarán/factura):
  `TrasBorrarPedidoSinLineas` = lo del borrado normal (aviso y `PedidoBorradoMensaje`: la lista lo quita y cierra o cambia el detalle).
  Plantilla al modificar: aviso, `PedidoBorradoMensaje`, `NumeroPedidoEnEdicion` = Nothing y se cierra sin abrir el pedido.
- Tests: PedidoVentaTests `PedidoSinLineasDetalleTests`, PlantillaVentaTests `PedidoSinLineasPlantillaTests`.

### Productos repetidos al modificar un pedido (gemela de NestoAPI `ReglaProductosRepetidos`, Carlos 11/12/26)
- Contrato: con `AvisaRepetidos = true`, el PUT api/PedidosVenta que añade en una línea nueva un producto que el pedido ya tenía da 409
  `PRODUCTOS_REPETIDOS` sin guardar nada, con `error.details.repetidos` = [{producto, nombre, cantidadQueYaTenia, cantidadQueSeAnade}] y
  `puedeConfirmar`; repetido con `ConfirmarRepetidos = true`, se guarda como antes. Detalle en NestoAPI `docs/claude/pedidos-venta.md`.
- `ProductosRepetidosException` (Nesto.Models, mismo patrón que `PedidoSinLineasException`) y su `GuardarPreguntando`, ahora el eslabón
  más interior de `GuardadoPedidoConAvisos` (y del reintento «modificarlo de todos modos» del detalle): pone `AvisaRepetidos = True` SOLO
  durante la llamada (Finally → Nothing: no viaja en ningún otro guardado, ni al unir pedidos), pregunta con la lista
  (`Pregunta(numero)`: «El pedido N ya tenía el producto P (NOMBRE): tenía A y se añaden B. ¿Lo añade igualmente en otra línea?», varios
  uno por renglón) → Sí: `ConfirmarRepetidos = True` y repite; No: `GuardadoCanceladoPorProductosRepetidosException` (hereda de la de
  fecha de entrega: no se guarda y se sigue editando con las líneas en pantalla). No confirmable: el mensaje de la API.
- Convivencia: cada eslabón confirma su flag en el pedido y no lo vacía, así que si tras confirmar uno llega otro 409 se pregunta el
  siguiente sin volver a preguntar lo ya confirmado. `GuardadoPedidoConAvisos` vacía las confirmaciones al empezar un guardado nuevo,
  salvo con `conservarConfirmaciones:=True` (el reintento «modificarlo de todos modos» de la plantilla).
- `AvisaRepetidos`/`ConfirmarRepetidos` en `PedidoVentaDTO` solo viajan con valor y no cuentan como cambio sin guardar.
- Tests: PedidoVentaTests `ProductosRepetidosDetalleTests`, PlantillaVentaTests `ProductosRepetidosPlantillaTests`.

### Cajas: «Pago de un efecto liquidado» y cobros reservados (gemela de api/Cobros, Carlos 11/12/26)
- Caso: el cliente paga un recibo domiciliado ya girado en una remesa (vendrá devuelto, a veces con los 3 € de gastos), en la oficina
  o en una tienda, en efectivo, con tarjeta o por transferencia; antes solo se podía apuntar «A CUENTA». Opción GENÉRICA: pagar
  contra un efecto ya liquidado; la API decide qué hacer (estrategias ReciboGirado / Defecto). Contrato REAL en NestoAPI
  `docs/claude/facturacion-contabilidad.md`, «Corte A1…A6».
- Pestaña Cobros (`CobrosCajaView`, también en `CobroCajaDialog`): casilla «Pago de un efecto liquidado», la ve CUALQUIERA que cobre en
  Cajas (también las tiendas) y con cualquier forma de cobro; cambiar de forma de cobro NO la apaga. Encendida, la rejilla cambia a
  `GET api/Cobros/EfectosLiquidados?cliente=&meses=3` (selección única; «Qué es» Recibo girado / Otro efecto ya liquidado y
  «Situación» ya devuelto / ya con cobro reservado; `Remesa` es int), el total cobrado se propone = Importe + GastosPrevistos (se
  puede cambiar) y no hay «a cuenta». «Contabilizar» = `POST api/Cobros/EfectoLiquidado` con `FormaPago` EFC/TAR/TRN según el botón
  (`FormaPagoCobroEfectoLiquidado`), `CuentaCobro`, `Diario`, `Delegacion` y `FormaVenta` de la caja (vacíos si Nesto no los conoce:
  los pone la API con los parámetros del usuario): ensayo → confirmación con concepto, estrategia y líneas (`TextosEfectoLiquidado`)
  → real, con la MISMA `Clave` (Guid por intento). Solo son preguntas los 409 con `details.puedeConfirmar` = true
  (`COBRO_IMPORTE_NO_CUADRA` por encima del efecto + gastos y `COBRO_REPETIDO`; `CobrosApiException.EsPregunta`): Sí → `Confirmar` =
  true, que se queda para el real. `EFECTO_NO_LIQUIDADO`, `EFECTO_YA_DEVUELTO`, `COBRO_YA_RESERVADO`, el importe por debajo del
  efecto, 400 y 403: su mensaje. 503 `COBROS_RESERVADOS_SIN_TABLA` y 404 (`NoDisponible`): «todavía no está disponible» y se apaga.
  Al terminar: asiento (o el `Mensaje` si `YaEstaba`) y, con recibo girado, hasta cuándo se espera la devolución; se relee todo.
  Apagada, el cobro de siempre. Código en `CajasViewModel.EfectosLiquidados.cs`; servicio en `IClientesService` de Cajas.
- Lista de deudas: un apunte con `reservadoA` (aditivo en GET api/ExtractosCliente) sale gris, con «Reservado al recibo …» y no se
  puede elegir (fila deshabilitada y `OnSeleccionarDeudas` lo descarta).
- Pestaña «Cobros reservados» de Cajas (solo Administración, Dirección e Informática: `PuedeGestionarCobrosReservados`; se lee al
  abrirla): `GET api/Cobros/Reservados?estado=` (Reservado, Avisado, Liquidado, LiquidadoEnParte, Liberado; vacío = todas, las vivas
  primero) y «Liberar…» solo con una viva (Reservado/Avisado) = motivo obligatorio con `GetText` (cancelar, vacío o solo espacios:
  no se llama a la API) → `POST …/Reservados/{id}/Liberar?ensayo=true&motivo=` (motivo sin blancos y con `Uri.EscapeDataString`) →
  confirmación con lo que pasa y el motivo → `ensayo=false&motivo=` → se relee. La API devuelve la RESERVA (`CobroReservado`, en el real con Estado Liberado), no un asiento: no toca la
  contabilidad y el cobro pasa a saldo libre del cliente.
- ENLACE DE PAGO de un efecto liquidado (NestoAPI corte A6): en la ficha del cliente, pestaña «Deudas»
  (`ClienteComercialViewModel.EfectoLiquidado.vb`, `Ventanas/ClienteComercial.xaml`), casilla «Pago de un efecto liquidado» para
  todos: la rejilla cambia a los efectos liquidados (la misma GET que Cajas, `ClientesService.UrlEfectosLiquidados`), selección única,
  importe propuesto = Importe + GastosPrevistos (editable) y «Reclamar Deuda» hace `POST api/Pagos` con `EfectoLiquidado` = Id (la
  empresa y el contacto del recibo; sin `Efectos` ni `ExtractoClienteId`; concepto vacío o genérico → lo pone la API). SIEMPRE por
  NestoPago (nuestra página: el cobro lo apunta la API al pagarse el PagoTPV; Paygold no pasa por ahí). Importe por encima del recibo
  más los gastos previstos (11/12/26): 409 `COBRO_IMPORTE_NO_CUADRA` con `puedeConfirmar` y el desglose (`CobrosApiException.ImporteRecibo`,
  `GastosPrevistos`, `ImportePedido`, `Maximo`) → pregunta con las cifras (`TextosEfectoLiquidado.PreguntaImporteEnlace`) y, si acepta, el
  mismo POST con `Confirmar` = true; si no, nada. Por debajo del recibo no es confirmable: su mensaje. Resto de 400/409 su mensaje
  (`EFECTO_YA_DEVUELTO` + «marque el impagado»), 503/404 mensaje claro y se apaga; al cambiar de cliente se apaga. Apagada, como
  siempre. El enlace de pago del pedido (detalle, plantilla y pestaña «Pedidos» de la ficha) NO lo tiene: paga un pedido, no efectos.
- Tests: CajasTests `CajasEfectoLiquidadoTests`; ViewModels.Tests `ClienteComercialEnlaceEfectoLiquidadoTests`.

### Pedido de compra: «Crear albarán» sin factura (gemela de NestoAPI `POST api/PedidosCompra/{empresa}/{pedido}/Albaran`, Carlos 11/12/26)
- Caso: pedido 221022 (Santiago), una devolución de −20 con 16 en ALG; antes solo había «albarán y factura» y el error no decía qué faltaba.
- Botón «Crear albarán» en el detalle del pedido de compra, junto a «Imprimir» y «Enviar». Habilitado con el pedido guardado (Id ≠ 0), sin
  cambios en las líneas desde que se cargó, guardó o envió (`HayCambiosPendientes` por `TextosAlbaranCompra.HuellaLineas`) y sin estar ocupado.
- Flujo (`DetallePedidoCompraViewModel.CrearAlbaranAsync`): ensayo (`Ensayo = true`, `Lineas` vacía = todas las pendientes: la rejilla no
  trabaja con selección múltiple) → si `PuedeCrearse`, confirmación con el resumen (`TextosAlbaranCompra.Resumen`: lo que entra con
  cantidades e importes, lo que no y por qué, avisos de stock con «FALTAN N» y el total) → el mismo cuerpo con `Ensayo = false` → aviso
  con el nº de albarán y el pedido recargado. Si no puede crearse, el resumen como error y no pregunta.
- Errores: `AlbaranCompraApiException.DesdeRespuesta` (`error.message` tal cual, `code`, `details.lineas` como avisos de stock con
  `STOCK_INSUFICIENTE_DEVOLUCION` o líneas rechazadas con `LINEAS_NO_ALBARANABLES`); `TextosAlbaranCompra.Error` añade el detalle por línea.
  404 «No HTTP resource» = API anterior (`MENSAJE_SIN_API`).
- Permiso (11/12/26): la API solo lo deja a Compras, Administración, Dirección e Informática. `GET api/PedidosCompra/Albaran/PuedeCrear`
  (`IPedidoCompraService.PuedeCrearAlbaran`, bool?) se pide al crear el detalle y el servicio guarda la respuesta en un estático para toda
  la sesión (una vez, no en cada pedido); false = el botón no se ve (`PuedeCrearAlbaran`, `UniformGrid` para que los otros dos ocupen el
  ancho). Si falla, 404 (API anterior) o respuesta rara: null, no se guarda y el botón se ve como antes. Un 403 al crearlo enseña el texto
  de la API (cadena JSON, la lee `HttpErrorHelper`).
- Tests: PedidoCompraTests `CrearAlbaranPedidoCompraTests` y `PermisoCrearAlbaranPedidoCompraTests`.

### Pedido de compra: «Crear factura» (Nesto#665, gemela de NestoAPI#929 `POST api/PedidosCompra/{empresa}/{pedido}/Factura`, 17/12/26)
- Botón «Crear factura» junto a «Crear albarán», con las mismas condiciones (guardado, sin cambios, no ocupado) y su permiso aparte:
  `GET api/PedidosCompra/Factura/PuedeCrear` (`IPedidoCompraService.PuedeCrearFactura`, guardado en un estático; null = se ve).
- Flujo (`DetallePedidoCompraViewModel.CrearFacturaAsync`): pide el número (propone el `FacturaProveedor` del pedido) y la fecha (hoy) →
  ensayo → si el aviso `FECHA_COMPRAS_CERRADA` trae `FechaPropuesta`, pregunta si usarla y repite el ensayo con ella → si no
  `PuedeCrearse`, el resumen como error → confirmación con «No» por defecto y el resumen (`TextosFacturaCompra.Resumen`: base e IVA por
  tipo, total, vencimientos, líneas sin albarán y avisos, los que bloquean con «NO SE PUEDE») → el mismo cuerpo con `Ensayo = false` →
  aviso con la factura y el asiento (el `Mensaje` de la API) y el pedido recargado.
- Errores: `FacturaCompraApiException.DesdeRespuesta` (`error.message`, `code` y `details.fechaPropuesta`); 404 «No HTTP resource» = API
  anterior. Tests: PedidoCompraTests `CrearFacturaPedidoCompraTests`.

### Pedido de compra: «Nuevo pedido» en blanco (Nesto#661, 17/12/26)
- Botón «Nuevo pedido» bajo la lista de pedidos de compra (`ListaPedidosCompraViewModel.NuevoPedidoCommand`): pide el número del proveedor,
  `IPedidoCompraService.CargarPedidoNuevo` llama a `GET api/PedidosCompra/{empresa}/Nuevo?proveedor=` (forma y plazos de pago de
  CondPagoProveedores con importe mínimo 0, IVA, periodo, días en servir y primer vencimiento, como `prdCrearPedidoCmpAuto`) y abre el
  detalle con `PedidoParameter`, como un pedido sin crear. Nada se graba hasta «Guardar pedido» (el POST de siempre); sin ninguna línea, no
  se guarda («Añada al menos una línea…», `TextosPedidoCompraNuevo.MotivoNoGuardar`). Líneas de producto, cuenta o texto con el grid de
  siempre (columna «Tipo de Línea» e «Insertar línea» de #664).
- Sin condiciones de pago, el 409 de la API se enseña tal cual («Póngale en su ficha la forma y los plazos…») y no se abre nada: el detalle
  no deja elegir plazos a mano. API anterior (404 sin ruta): «El servidor todavía no sabe preparar un pedido de compra nuevo.»
- El pedido nuevo no aparece en la lista hasta recargarla. Tests: `PedidoCompraNuevoTests`.
- Nesto#662: tras crearlo se vuelve a leer (`RecargarRecienCreadoAsync`) para tener los números de línea y la `Version`; sin eso, el
  siguiente «Guardar» mandaría las líneas otra vez como nuevas.

### Pedido de compra: cabecera visible y «Guardar pedido» de verdad en uno que ya existe (Nesto#662, gemela de NestoAPI#932, 18/12/26)
- Encima de las líneas: nº de documento del proveedor (`FacturaProveedor`, ≤ 20), fecha, forma de pago (`SelectorFormaPago`), plazos
  (`SelectorPlazosPago`, sin cliente: la lista se lee al tener `FormaPago`) y primer vencimiento, en `PedidoCompraWrapper` con aviso de
  cambio. Editable mientras ninguna línea esté facturada (estado ≥ 4, `TextosGuardarPedidoCompra.EstaFacturado`); si no, deshabilitada con
  el porqué. Las líneas con albarán o factura (estado ≥ 2) en gris, sin editar y con el motivo en la descripción emergente (estilo de celda
  `CeldaLinea`, las columnas con su `BasedOn`), y una línea que lo explica.
- «Guardar pedido» en un pedido que ya existe (`DetallePedidoCompraViewModel.GuardarCambiosAsync`), activo solo con cambios (huella de
  líneas y de cabecera, comentarios incluidos): `PUT api/PedidosCompra/{empresa}/{pedido}/Cambios` con `{ Pedido, Version }` (la `Version`
  del GET, aditiva en `PedidoCompraDTO`). Al guardar, el `Mensaje` de la API (dice las líneas que no ha tocado) y se recarga el pedido con
  su versión nueva. 409 `PEDIDO_COMPRA_CAMBIADO`: pregunta con el texto de la API si recargar; si sí, recarga y deja escrito encima de las
  líneas lo que el usuario había cambiado (`TextosGuardarPedidoCompra.ResumenCambios` contra la copia del pedido al cargarlo) hasta
  «Ocultar»; si no, se queda como estaba. Otros errores: el mensaje de la API (`GuardarPedidoCompraApiException`; 404 sin ruta = API
  anterior). Sin `Version` (API anterior) no se llama. El PUT de siempre (`ModificarPedido`) sigue solo para «Enviar pedido».
- «Enviar pedido» con cambios sin guardar ya no envía (el PDF sale de lo guardado) y tras enviar se recarga el pedido (cambian la ruta del
  PDF y las fechas de recepción, y con ellas la versión). Tests: PedidoCompraTests `GuardarCambiosPedidoCompraTests`.

### Pedido de compra: elegir la cuenta, el IVA y la imputación de cada línea (Nesto#663, 29/12/26)
- Rejilla: tipo de línea por su nombre (`TiposLineaPedidoCompra`), «Producto o cuenta» con el buscador común (`AutocompleteBehavior`: cuentas
  en el tipo 2, productos en el 1), IVA en una lista con su porcentaje (`PedidoCompraWrapper.TiposIva`: los `ParametrosIva` del proveedor más
  los códigos que ya lleven las líneas). Las líneas de texto ya no desaparecen por ir a 0 unidades. Debajo de los totales, el total por tipo
  de IVA (`ReglaIvaPorTipoCompra.PorTipo`, del que sale también el total).
- La cuenta la completa la LÍNEA (`LineaPedidoCompraWrapper`), no `CuentaContableBehavior` (la buscaría dos veces): «629.1» → 62900001, su
  nombre al texto (si estaba vacío o era el de la cuenta anterior), su IVA si no tenía, y en rojo si «no existe o está anulada» (la API no
  distingue una cosa de la otra). Avisa, no impide guardar. Al abrir un pedido se comprueban las cuentas de las líneas que aún se pueden cambiar.
- Recuadro bajo la rejilla con delegación, forma de venta, departamento y centro de coste de la línea de cuenta elegida
  (`ImputacionLineasCompraViewModel`). Departamento y centro de coste se escriben o se eligen entre los usados con ese proveedor: la API no
  tiene lista de ninguno. Las listas solo crecen (quitar el código elegido lo borraría de la línea) y NO se usa `SelectorFormaVenta` (al pasar
  a una línea sin forma de venta le pone la de la anterior).
- Propuesta de la última factura (`GET …/Proveedores/{proveedor}/FacturasAnteriores`, `ReglaImputacionCompra.Para`): al elegir la cuenta
  rellena solo lo vacío; «Usar los datos de la última factura» lo cambia todo menos el importe. Con dos valores distintos no elige ninguno.
  Se lee una vez por proveedor y solo entonces, no al abrir el pedido (su SQL está sin medir). Sin permiso (403), se dice en el recuadro.
- El GET del pedido devuelve esos cuatro campos y el PUT …/Cambios no toca los que no van (null), así que el aviso provisional que salía al guardar
  se quitó el mismo día. El departamento o centro de coste que se borra va como cadena vacía (`TextosGuardarPedidoCompra.ParaGuardar`), que para la
  API es «quitarlo». No publicar antes que esa API: con la anterior, guardar dejaba las líneas en ALG/VAR y sin departamento.
  Tests: `ImputacionLineasCompraTests`.

### Extracto de proveedor: movimientos pendientes y elegir uno («Liquidar con») (Nesto#668, 29/12/26)
- Módulo PedidoCompra. Consulta: cinta Proveedores › Pedidos › «Extracto Proveedor» (la ven los mismos que «Pedidos») y menú lateral
  Administración y contabilidad › Pagos › «Extracto de proveedor»; `ExtractoProveedorView`, admite el parámetro de navegación `proveedor`.
- Elegir un movimiento desde otra ventana: `ISelectorMovimientoProveedor` (Infrastructure/Contracts) por constructor y
  `await selector.Elegir(proveedor, empresa)`: el `MovimientoExtractoProveedor` elegido (`Id` = nº de orden, con su `Empresa`) o null.
- La lista (`MovimientosProveedorViewModel` y `MovimientosProveedorPanel`) es la misma en la ventana y en el diálogo. Hermana de la de
  Extracto de cliente, que no se ha tocado: allí casi todo es liquidar, señales, fichas equivalentes y facturas en PDF.
- Contrato: `GET api/ExtractoProveedores/Pendientes?proveedor=&empresa=` (empresa opcional). La ruta es propia a propósito: con
  `ExtractoProveedores?proveedor=` una API sin el endpoint devolvería la tabla entera. No publicar antes que la API que lo tenga.
- Tests: PedidoCompraTests `ExtractoProveedorTests`.

### «Factura de proveedor»: contabilizarla en un paso (Nesto#660, 29/12/26)
- Módulo PedidoCompra, `FacturaProveedorView` / `FacturaProveedorViewModel` (reglas y textos puros en `Models/FacturaProveedor.cs`, llamadas en
  `ServicioFacturaProveedor`). Sustituye a «Factura rápida» de Nesto viejo. Cinta Proveedores › «Facturas» y menú lateral Administración y
  contabilidad › Pagos. Solo sale a quien diga `GET api/FacturasProveedor/PuedeUsar` (parámetro `Compras.UsarFacturaProveedor`, de momento
  Carlos); lo pregunta la cinta. Los endpoints siguen con sus permisos.
- Siempre empresa 1 (`POST api/PedidosCompra/CrearAlbaranYFactura`). Al elegir proveedor: `GET …/Nuevo?proveedor=&fecha=` y las líneas de cuenta
  de su última factura SIN importe (reutiliza `ImputacionLineasCompraViewModel` y `LineaPedidoCompraWrapper` de #663). Las líneas sin importe no
  se mandan. Si tiene pedidos sin facturar, se avisa: aquí se crearía otro.
- «IVA incluido»: `ReglaImportesFactura.Bases` saca la base de lo escrito cuadrando por tipo. Hay totales imposibles (100,00 € al 21 %): se manda
  lo escrito como `TotalEsperado` y lo avisa la comprobación. Con pronto pago en el plazo, la base escrita es la FINAL (se sube el precio).
- «Comprobar» es obligatorio (la API no mira los avisos que bloquean al contabilizar de verdad) y cualquier cambio lo invalida; «Contabilizar» manda
  la MISMA petición sin `Ensayo`. Con las compras cerradas ofrece la fecha propuesta sin mover el vencimiento.
- Pago: banco + fecha del apunte, o «Liquidar con…» (`ISelectorMovimientoProveedor`, empresa 1); poner uno quita el otro.
- PDF: `POST api/FacturasProveedor/Leer` rellena lo leído y vacía lo que no se lee (no se queda el dato de la factura anterior); las bases van a la
  línea de su IVA solo si hay una. Se une DESPUÉS de crear la factura; si falla, la factura se queda y sale «Reintentar» (mientras la ventana esté
  abierta; después, comprobar otra vez la misma factura con el PDF ofrece unírselo). Sin respuesta del servidor no se dice que no se ha creado.
- Segunda fase: inmovilizado (no se propone), «Imprimir factura» y plantillas con nombre. No publicar antes que la API.
- Tests: PedidoCompraTests `FacturaProveedorTests` (con `NESTO_CAPTURAS`=carpeta deja una imagen de la ventana).

### Pedido de compra: total con el IVA redondeado por tipo e «Insertar línea» sin selección (NestoAPI#933 y Nesto#664, 17/12/26)
- `PedidoCompraDTO.Total` (C#) sobrescribe el de `PedidoBase` (ahora `Overridable`): bases agrupadas por tipo de IVA y de recargo, IVA y
  recargo redondeados POR TIPO (`ReglaIvaPorTipoCompra`, la misma regla que la API). Con un solo tipo, igual que antes.
- «Insertar línea» sin ninguna línea seleccionada (pedido vacío) fallaba con la posición −1: ahora la añade al final y la deja
  seleccionada (`DetallePedidoCompraViewModel.InsertarLinea`). Tests en `PedidoCompraDTOTests` y `DetallePedidoCompraViewModelTests`.
- **IRPF (17/12/26)**: `LinPedidoCmp.Total` ya resta el IRPF y el pedido también. `LineaPedidoCompraDTO.PorcentajeIrpf` (lo manda la API,
  aditivo) y su `Total` lo resta; `ReglaIvaPorTipoCompra.Total` = bases + IVA por tipo − `Irpf` (round(sum(base × %), 2), como
  `prdCrearFacturaCmp`). Junto al total del detalle, «IRPF −393,75 €; a pagar 2.231,25 €» si lo lleva (`PedidoCompraWrapper.TextoIrpf`), y
  el resumen de «Crear factura» dice el total antes del IRPF, el IRPF y lo que se paga (`TotalAntesIrpf`/`ImporteIrpf` de la previsión).
  Antes el total del pedido NO restaba el IRPF.

### Abono con las condiciones de la última venta (sugerencia 1660, Paloma; OK de Carlos 11/12/26)
- Detalle del pedido, pestaña «Líneas»: una línea NUEVA (id 0) de producto en negativo sin albarán copia el precio y el descuento de la última
  venta de ese producto a ese cliente (con albarán y cantidad positiva), en cualquier orden (producto y luego cantidad, o al revés; tecleado,
  pistola o buscador). Engancha en `CargarDatosProductoEnLinea` → `AplicarCondicionesAbonoAsync` (partial `DetallePedidoViewModel.UltimasVentasAbono.vb`).
- Fuente: el endpoint de la plantilla, `GET api/PlantillaVentas/UltimasVentasProductoCliente?…&soloVentas=true&maximo=5`
  (`ReglasUltimasVentasAbono.UrlUltimasVentas`, `IPedidoVentaService.LeerUltimasVentasProductoCliente`, modelo `UltimaVentaProductoCliente`).
  Desde NestoAPI 1cbaa938 trae pedido, albarán, factura, `precio`, cada descuento y `aplicarDescuento`: la línea lleva cada cosa a su sitio
  (precio, «Aplicar Dto.», descuento del producto y de línea; el del cliente y el PP NO se escriben: son de la ficha y de la cabecera).
  `ReglasUltimasVentasAbono.CondicionesParaAbono` calcula el neto como el detalle (`LineaPedidoVentaDTO.SumaDescuentos`) con el descuento
  del cliente de HOY (`DescuentoClienteDeHoy`: el de la línea guardada o el de la última línea de producto guardada del pedido; la API se lo
  pone a la línea nueva al guardar desde DescuentosCliente) y el PP del pedido; si se aparta más de un céntimo del `precioNeto` de la venta,
  ajusta el descuento de línea (4 decimales); si haría falta uno negativo, prueba sin «Aplicar Dto.»; si ni así (PP de hoy mayor), se queda
  sin descuento y lo dice. El panel lo marca («ajustado para igualar el neto»). API antigua (`pedido` 0 o `precio` nulo): como antes, SIN
  «Aplicar Dto.», precio bruto y el total en «Descuento» (`DescuentoLineaEquivalente`). Una llamada por empresa+cliente+producto (tarea
  compartida y guardada en el detalle; un fallo no se guarda).
- `ProductoBehavior` no pisa precio ni descuentos de una línea `ICondicionesPropiasEnLinea` (el wrapper, mientras sea línea nueva de abono).
  Lo cambiado a mano no se pisa: con el mismo producto (`ProductoCondicionesAbono`), cambiar la cantidad no recarga. Pasar a positiva = flujo normal.
- Panel bajo la rejilla (línea seleccionada en negativo sin albarán): las 5 últimas ventas (sin abonos) con pedido y factura, «En la línea»
  en la aplicada y «Usar» para copiar otra (también a una línea ya guardada sin albarán). Sin compras: «Este cliente no ha comprado este
  producto.» y la línea como hoy. Tests:
  PedidoVentaTests `UltimasVentasAbonoDetalleTests`, ControlesUsuario.Tests `EsLineaConCondicionesPropias_…`.

### Pedido nuevo de la plantilla en la pestaña «Pedidos» ya abierta (sugerencia 1677, OK de Carlos 14/12/26)
- Antes, grabar un pedido NUEVO en la plantilla abría siempre otra pestaña «Pedidos» y la que había se quedaba con la lista vieja.
  Ahora la plantilla llama a `IAbridorPedidos.AbrirRecienGrabado` (al principio SOLO con `esPedidoNuevo`; desde la segunda parte,
  también al modificar o ampliar; la ficha, rapports, avisos… siguen con `Abrir`: pestaña nueva) →
  `PedidoVentaViewModel.CargarPedidoRecienGrabado`.
- Regla pura `ReglaPestanaPedidosReutilizable` (módulo PedidoVenta): de las pestañas `PedidoVentaViewModel` de MainRegion
  (`IServicioNavegacion.ViewModelsDeLaRegion`, aditivo), solo las `SinCambios`; entre ellas la activada más recientemente
  (`OrdenActivacion`, que apunta el VM al recibir `IConActivacion.IsActive`) o la primera; ninguna → pestaña nueva como antes. Las
  demás no se cierran.
- Qué es «sin cambios» (`EstadoDelDetalle`, la lógica que ya había): `TieneCambiosSinGuardar` (pedido nuevo, cabecera, cupón) y, para
  líneas, prepagos y vencimientos, la fusión de «Recargar conservando mis cambios» (`FusionCambiosPedido.Fusionar(foto, pantalla,
  copia de la foto)` sin cambios). No se sabe (→ no se toca): guardando, sin foto (`_fotoAlCargar` Nothing), lista sin cargar u ocupada,
  pedido elegido sin detalle a la vista, o un detalle que no es `DetallePedidoViewModel`.
- La reutilizada se activa (`ActivarVista` con el VM) y su lista (`MostrarPedidoRecienGrabadoAsync`): «Volver a mis pedidos» sin
  filtros ni casillas «Sólo…», relee la API y elige el pedido (si aún no sale, uno nuevo arriba). Sin preguntas nuevas.
- Tests: PedidoVentaTests `PestanaPedidosReutilizableTests`; Infrastructure.Tests `ViewModelsDeLaRegion_…`; PlantillaVentaTests
  (`MantenerPlantillaAbiertaTests`, `PagoAPlazosPlantillaTests`, `ProductosRepetidosPlantillaTests`, `PedidoSinLineasPlantillaTests`).
- Segunda parte (Carlos 14/12/26): modificar y ampliar con la plantilla TAMBIÉN van por `AbrirRecienGrabado` (la misma regla; ya
  nada de la plantilla usa `Abrir` salvo «abrir también el pedido nuevo» de la ampliación, caso 931007). El caso habitual (la pestaña
  enseñaba ESE pedido y se pulsó «Modificar con plantilla»): su detalle tiene la copia vieja sin nada sin guardar (la banda de «el
  pedido ha cambiado» no cuenta), se reutiliza, se elige el resumen de la lista releída y el detalle se vuelve a abrir y lee el pedido
  de la API: la copia vieja no se queda, así que ni banda ni 409. Si la lista no se puede releer y el pedido ya era el elegido (el
  mismo objeto), `MostrarPedidoRecienGrabadoAsync` vuelve a abrir el detalle a propósito (`CargarResumenSeleccionado`).

### Pedido recordado al entrar en «Pedidos» que se ha pasado a la otra empresa (novedad 1674, Carlos 14/12/26)
- Al entrar, `cargarPedidoPorDefecto` elige `UltNumPedidoVta` de `EmpresaPorDefecto` con `ResumenPedido.EsPedidoRecordado`. El
  detalle (`LeerPedidoRecordadoAsync`) lo lee con `IPedidoVentaService.cargarPedidoSiExiste` (404 → Nothing; lo demás lanza como
  `cargarPedido`): en su empresa, una llamada como siempre; con 404, en la otra de la pareja (`Constantes.Empresas.EmpresaDeLaPareja`,
  1 ↔ 3) y el resumen pasa a esa empresa; en ninguna, sin error: `PedidoRecordadoNoEncontradoMensaje` y la lista que lo tiene elegido
  (el mismo objeto) quita la selección. El aviso solo vale para la primera carga. Red/500 se siguen enseñando. Agencias ya lo hacía
  (`LeerPedidoParaAgenciaPorNumero` con `incluirEspejo`, 404 = Nothing): no se ha tocado. Tests: `PedidoRecordadoOtraEmpresaTests`.

### Club Oro y Platino: aprobar las propuestas (gemela de NestoAPI#918 corte 3, Carlos 14/12/26)
- Contrato en NestoAPI `docs/claude/club-oro-platino.md` y `ClubController` (api/Club); la API NO se ha tocado. Nada es automático: la API
  propone y Alberto (calle), Manuel (teléfono) o Dirección aprueban aquí.
- Dónde: cinta Clientes › Club › «Club Oro y Platino» (`AbrirClubOroPlatinoCommand` de `CrearClienteViewModel`, para todos); menú lateral
  Clientes › Club. También la campana: los avisos del club traen `Datos["vista"] = "ClubOroPlatino"` (`NotificacionBuzon.DATO_VISTA_CLUB_ORO_PLATINO`)
  y abren `ClubOroPlatinoView` (módulo Cliente; `ClubOroPlatinoViewModel`, `IServicioClubOroPlatino`).
- Quién ve qué y quién aprueba lo decide la API: no hay un «puede aprobar» que leer, así que los botones están para todos y el 403 se enseña
  tal cual. Los errores del club traen `{Codigo, Mensaje}` (no `Message`): `ServicioClubOroPlatino.Error` los lee y, si no, lo común de
  `ErroresApiReparto` (el 403 del controlador es una cadena JSON; un servidor sin el club, «cuando se actualice el servidor»).
- Pestaña «Propuestas pendientes» (`GET api/Club/Propuestas`, solo `Pendientes`): casilla por fila, «Marcar las visibles»/«Desmarcar»;
  «Aprobar»/«Rechazar…» van sobre las marcadas visibles o, sin ninguna, sobre la elegida. Confirmación con la lista («Va a aprobar N
  propuestas…»); rechazar pide UN motivo obligatorio (≤ 500) para todas y avisa de que rechazar una bajada o salida de quien no llega la
  mantiene como excepción. Una llamada por propuesta (`POST …/{id}/Aprobar|Rechazar?ensayo=false`), se vuelve a leer y, con fallos, «Aprobadas
  2 de 3. No se han podido:» con el texto de la API de cada una (una sola: su texto tal cual).
- Pestaña «Miembros» (`GET api/Club/Miembros`), solo lectura: nivel, desde, suspendida (fila en rojo), compras, mínimo, % y lo que le falta,
  situación, excepción. No hay Excel en la API: `ClipboardCopyMode="IncludeHeader"` (Ctrl+A, Ctrl+C y pegar en Excel).
- Filtros comunes y en local (una lectura de cada lista): nivel (el actual o el propuesto), equipo (`Aprobador` Calle/Telefono), vendedor
  (los de las dos listas) y búsqueda por el principio del número o parte del nombre. Lo marcado que deja de verse se desmarca.
- Arriba, en amarillo (`ReglasPantallaClub.AvisoArriba`): club apagado → «todavía no está activado» (las propuestas se pueden aprobar
  igual); antes de la fecha, la de la API; sin tablas, solo «no está preparado en el servidor»; sin ningún cálculo, lo dice. Lista vacía:
  «No hay propuestas pendientes» / «con estos filtros».
- Pestaña «Proponer una excepción» (`POST api/Club/Excepciones`): cliente, nivel y motivo; «Comprobar» (ensayo) y «Hacer la excepción» solo
  con un ensayo bueno de esos mismos datos, con confirmación; los 409 (tope del 10 %, `NO_ES_EXCEPCION`, `YA_ES`, `SIN_FOTO`) en rojo bajo
  los botones. Tests: ClienteTests `ClubOroPlatinoTests`, ControlesUsuario.Tests (campana) y `CrearClienteViewModelNavegacionTests`.

### Rapports: «Quitar de mi listado», qué se hará con cada otro contacto (sugerencia 752, NestoAPI 9b74c407, 14/12/26)
- `OtroContactoDejarDeVisitar` lee los dos campos aditivos de `GET api/Clientes/DejarDeVisitar/OtrosContactos`: `SoloVendedor` (está en
  estado 7: al confirmarlo solo se le cambia el vendedor) y `QueSeHara` (texto de usted). Con `SoloVendedor`, `Descripcion` termina en
  « — {QueSeHara}», porque «¿Quiere quitarlos también de su listado?» no es exacto para ese. Con la API anterior, como antes.
  Tests: `QuitarOtrosContactosTests`.

### Rapports: el contacto «de trabajo» al registrar un rapport nuevo (sugerencia 1610, gemela de NestoAPI, Carlos 04/12/26 y 14/12/26)
- Contrato y regla en NestoAPI `docs/claude/clientes.md` (`GET api/SeguimientosClientes/ContactoDeTrabajo`, `ReglaContactoDeTrabajo`):
  la API decide con el usuario del token (calle → contactos en estado 0, teléfono → estado 9, quien no es vendedor → `Nada`).
- `RapportViewModel.ElegirContactoDeTrabajoAsync`, al pulsar «Guardar» y SOLO con `rapport.Id = 0`, antes de todo lo demás (el botón se
  apaga mientras consulta): `Proponer` → «¿Es correcto?» y, si dice que no, «¿Quiere registrar el rapport en el contacto N, desde el que
  ha empezado?» (No por defecto: no se guarda); `Elegir` → `GetText` con la lista «Contacto 0 · Nombre (Dirección)» y el primero
  propuesto (vale también el actual; cancelar no guarda; uno fuera de la lista, error y no se guarda); `Avisar` → Sí guarda en el actual,
  No no guarda. No guardar nunca pierde lo escrito. Si ya se ha preguntado, no se repite la del estado 7 (`ConfirmarContactoNoVisitable`).
- Al cambiar de contacto: `rapport.Contacto` (en `SeguimientoClienteDTO` ahora avisa del cambio, como `Cliente`, y el selector lo enseña),
  `VendedorEstetica` = el `Vendedor` del contacto elegido y `VendedorPeluqueria` vacío (para «Quitar de mi listado» en ese mismo guardado).
- `RapportService.LeerContactoDeTrabajo`: `CrearSinReintentos` de 5 s; no 2xx, respuesta sin `Accion` o excepción → Nothing y se guarda
  como siempre, sin mensaje; la excepción (tiempo agotado incluido) va a ELMAH por `IServicioRegistroErrores`.
- Tests: RapportsTests `ContactoDeTrabajoTests` (uno, varios, ninguno, nada, fallo, API anterior, rapport ya guardado, URL, JSON).

### Informes: «Informe completo de clientes» y «Fichas sin contactar» (sugerencia 1795, Sancho, Carlos 28/12/26)
- Reglas en NestoAPI `docs/claude/clientes.md`. En la pestaña «Informes», grupo «Clientes» (lo pone `RapportsMenuBar`), los dos botones.
  «Fichas sin contactar» sigue ADEMÁS en Clientes › Rapports: los favoritos del menú lateral se guardan por la clave de la cinta
  (pestaña › grupo › botón) y moverlo se los quitaría a quien ya lo tenga fijado.
- El informe pregunta antes el periodo (`PeriodoInformeClientesDialog`, del 1 de enero a hoy) y llama a `POST
  api/SeguimientosClientes/InformeClientes/Correo?desde=&hasta=` (202): se enseña el `Mensaje` de la API. El Excel llega por correo; Nesto
  nunca lo abre ni lo descarga.
- Tests: RapportsTests `InformeClientesTests`.

### Pedido: avisos del modo de facturación al guardar (gemela de NestoAPI#926, incidencia 1685, Carlos 15/12/26)
- Regla y avisos en NestoAPI `docs/claude/pedidos-venta.md` (sección «NestoAPI#926»). El PUT puede traer `ModoFacturacionPorPlazos` (la
  API lo ha pasado a «Al completar el pedido» porque los plazos no son los de la ficha) y `ModoFacturacionNoGuardado` (tras guardar, el
  modo no es el que se pidió). El usuario tiene que enterarse SIEMPRE de que ha cambiado el modo.
- UNA función: `AvisoPedidoModel.MostrarModoFacturacion` (constantes `TIPO_MODO_FACTURACION_POR_PLAZOS`, `TIPO_MODO_FACTURACION_NO_GUARDADO`,
  `TITULO_MODO_FACTURACION` = «Facturación del pedido»), con el `Mensaje` de la API tal cual: el primero como notificación; el segundo
  como `ShowError` (que no lleva título: «Facturación del pedido:» va delante del mensaje). La llaman `DetallePedidoViewModel.
  ProcesarAvisosModificacion` (guardar y guardar antes del albarán/factura) y `PlantillaVentaViewModel.CrearPedidoAsync` al modificar.
  No hay más sitios que hagan el PUT del pedido de venta.
- El combo enseña lo que ha quedado en la BD: el PUT va con `?devolverPedido=true`, la API relee el pedido al final (modo efectivo) y
  el detalle lo adopta (`AdoptarPedidoGuardadoSiLoHay`). Con una API que no lo devuelva, la pantalla se queda con lo que tenía.
- Tests: PedidoVentaTests `ModoFacturacionAvisosTests`, PlantillaVentaTests `ModoFacturacionAvisosPlantillaTests`.

### Ficha comercial: anular cuando deje de tener deuda (Carlos 28/12/26)
- Al guardar una ficha en nulo con deuda (o productos sin servir), la API contesta 400 `CLIENTE_NO_ANULABLE` con
  `details.puedeAnularCuandoNoDeba`: se pregunta «¿Quiere que se anule sola cuando deje de tener deuda?» y, con «Sí», `POST
  Clientes/{empresa}/{cliente}/AnulacionPendiente` (con el motivo y el comentario del cambio de estado). El estado de la pantalla vuelve
  al guardado: la ficha sigue activa hasta que la anula el proceso de la noche. Los demás cambios siguen en pantalla sin guardar y se dice.
- Arriba de la ficha: «Se anulará cuando deje de tener deuda (pedido por X el dd/MM)» con «Cancelar» (`DELETE …/{id}`). Con una API
  anterior, sin la tabla o sin respuesta no se pinta nada y el error es el de siempre.
- Código en `ClienteComercialViewModel.AnulacionPendiente.vb`; tests `ClienteComercialAnulacionPendienteTests`. Contrato y reglas en
  NestoAPI `docs/claude/clientes.md`.
- «Quitar de mi listado» de los rapports con «pasar a nulo» hace la misma pregunta y el mismo POST: lo común está en
  `Infrastructure/Shared/AnulacionCuandoNoDeba.cs`. `RapportService` lanza `ClienteNoAnulableException` y
  `RapportViewModel.OfrecerAnulacionCuandoNoDebaAsync` pregunta: «Sí» lo pide para el contacto que la API iba a anular
  (`details.contacto`; sin él, el del rapport) y desmarca la casilla; «No» la deja marcada. El rapport ya está guardado en los dos casos.
  Con otros contactos la API no ha quitado ninguno y se dice. Tests `AnulacionCuandoNoDebaRapportTests`.

### Ficha comercial: «Modificar cliente…» junto a las personas de contacto (sugerencia 1687, Laura; OK de Carlos 15/12/26)
- La lista de personas de la ficha (`Ventanas/ClienteComercial.xaml`, `dgrPersonasContacto`) SIGUE de solo lectura. El botón
  «Modificar cliente…» (`ClienteComercialViewModel.ModificarClienteCommand`, en `ClienteComercialViewModel.ModificarCliente.vb`) abre
  `CrearClienteView` en MainRegion con `empresaParameter`/`clienteParameter`/`contactoParameter` del cliente Y CONTACTO que se ven (como
  `PlantillaVentaViewModel.NavegarAClienteCrear` y «Fichas equivalentes»). Deshabilitado sin cliente cargado o sin navegación.
- `Navegacion` y `Mensajero` llegan como opcionales al constructor largo (el del contenedor); los tests los ponen como propiedades.
- Al volver: escucha `ClienteCreadoMensaje` solo desde que se pulsa el botón; si se guarda ESE cliente/contacto y la ficha sigue en él,
  `ActualizarClienteAsync` la relee y deja de escuchar; otro cliente guardado no cuenta; si la ficha ya enseña otro, no se toca.
- Permisos: ni la ventana (al modificar) ni el `PUT api/Clientes` (`ClienteCrear`, sin `[Authorize]` ni grupos) exigen nada hoy, y ya
  se llega a ella desde la plantilla y el selector de clientes: el botón no abre ninguna puerta nueva. Ojo: esa ventana guarda también
  el vendedor (`GestorClientes.PrepararClienteModificar`), sin el control de Nesto#458 de la ficha comercial.
- `CrearClienteView`: ToolTip en «Facturación Electrónica» («Recibirá las facturas por correo. En la app de clientes, además, verá precios
  y facturas y podrá gestionar a las demás personas del centro.»). Ahí solo se editan nombre, correo y esa casilla de cada persona.
- Tests: ViewModels.Tests `ClienteComercialModificarClienteTests`.
- Aviso antes de perder el cargo (OK de Carlos 15/12/26): la API, al modificar, pone el cargo 22 a quien tenga marcada «Facturación
  Electrónica» y, al desmarcarla, el de por defecto (14), no el que tenía. En `CrearClienteView`, al MARCAR la casilla con el ratón o el
  teclado (`Command` de la casilla → `CrearClienteViewModel.MarcarFacturacionElectronicaCommand`; nunca al cargar los datos) en una
  persona que ya existe (`Numero` ≠ 0) con un cargo distinto de 14 y de 22 (`ReglaCargoFacturacionElectronica.HayQuePreguntar`,
  `Constantes.Clientes.PersonasContacto`), se pregunta con «No» por defecto (`ShowConfirmationAnswer(…, porDefectoNo: true)`); con «No»
  la casilla vuelve a quedar sin marcar (`PersonaContactoDTO` avisa de los cambios de `FacturacionElectronica`). Personas nuevas, cargo
  por defecto, al desmarcar o sin cargo conocido: sin pregunta.
- El cargo sale de `GET Clientes/GetClienteCrear` (`PersonaContactoDTO.Cargo` `short?` y `CargoDescripcion` `string` de NestoAPI, que ya
  existían): Nesto los lee y NO los manda al guardar (`ShouldSerializeCargo`/`ShouldSerializeCargoDescripcion` = false).
- Tests: ClienteTests `CargoFacturacionElectronicaTests`.

### Detalle del pedido, pestaña Pago: plazos con entrada (sugerencia 1686, María José, pedido 933217; OK de Carlos 15/12/26)
- «Tiene entrada» = más de un plazo y el primero a 0 días y 0 meses, con los datos de los plazos que ya tiene Nesto
  (`PlazoPagoCompleto` del selector, solo si es el de `pedido.plazosPago`), nunca por el código «E…»:
  `DatosTransferenciaPedido.TienePlazosConEntrada`.
- «Copiar datos transferencia» (`EsPrepagoPorTransferencia`): TRN con PRE, CONTADO o plazos con entrada. Con la forma o los plazos de
  pago cambiados sin guardar (`FormaOPlazosPagoSinGuardar`, contra la foto del guardado) no se llama a la API: `GUARDE_ANTES_PLAZOS`.
  Sin guardar (sin número) sigue deshabilitado, con el ToolTip `GUARDE_ANTES_NUEVO`.
- Importe de «Mandar enlace pago» (`DetallePedidoViewModel.EntradaCobro.vb`): `ProponerImporteCobroAsync` propone el total y, si
  los plazos guardados tienen entrada, el `Importe` de `GET PedidosVenta/{empresa}/{numero}/DatosTransferencia` cuando trae
  `TieneEntrada = true` (con cualquier forma de pago), con «Entrada de 450,00 €» (`ImporteTotal`) al lado. API anterior (sin
  `TieneEntrada`), fallo, pedido sin guardar o plazos cambiados → el total. Lo escrito a mano no se pisa al recalcular (totales,
  tras guardar, al llegar los plazos); al cargar otro pedido, sí (`forzar`). La entrada NO pasa por el setter de `CobroTarjetaImporte`,
  porque ese setter pone su importe como `Efectos.ImporteTotal` del pedido (y cuadra el último efecto).
- Tests: PedidoVentaTests `EntradaPedidoTransferenciaTests`.

### Ficha comercial: recuperar un contacto en nulo (sugerencia 1691, Manuel; encargo de Carlos 15/12/26)
- El buscador de la ficha comercial NO es el `SelectorCliente`: es la `BarraFiltro` + `ListView` de `Ventanas/ClienteComercial.xaml`
  con `ClienteComercialViewModel.BuscarClientesAsync` (`GET Clientes?empresa=1&vendedor=&filtro=`). El `SelectorCliente` compartido
  (pedidos, plantilla, Rapports…) no se ha tocado y no pide nulos nunca (test en `SelectorClienteVerTodosLosVendedoresTests`).
- Casilla «Ver también los nulos» debajo de la barra (`VerTambienNulos`): desmarcada al abrir y sin recordarse. Marcada, la búsqueda
  añade `&incluirNulos=true` (la API pone los nulos detrás; una anterior lo ignora) y lleva SIEMPRE `vendedor` (vacío = todos para
  quien tiene `PermitirVerClientesTodosLosVendedores`): sin `vendedor` la API va por la acción del índice Lucene, que ignora
  `incluirNulos` (`UrlBusquedaClientes`). Desmarcada, la URL es la de siempre. Con la casilla, la oficina busca por la acción
  clásica (subcadena exacta, sin el orden del índice). Al cambiarla con un texto ya buscado (y filtros
  puestos), se repite la búsqueda con ese texto y se quitan los filtros puestos encima en local.
- En la lista, el nulo (`ClienteJson.EsNulo`, estado -1) lleva el texto `TextoEstadoNulo` (`nombreEstado` de la API o «Nulo») en rojo
  oscuro y lo demás en gris; el borde ya era rojo oscuro (`colorEstado`). `nombreEstado` no viaja en el PUT (`ShouldSerialize` false).
- La ficha de un nulo se abre entera (`GET Clientes?empresa=&cliente=&contacto=` no filtra por estado) y se recupera cambiando estado y
  vendedor y Guardar, con los permisos de siempre (`PuedeEditarComercial`). Recuperar dejando NV no se bloquea.
- Tras guardar bien, la ficha se relee de la API (`ReleerTrasGuardarAsync`): al anular la API deja el vendedor en NV aunque se mande
  otro, y así se ve NV y el `original` del siguiente guardado es el de verdad (sin 409 CLIENTE_CAMBIADO falso). Si no se puede releer,
  la pantalla se queda como está y se avisa en `mensajeError`. La fila de la lista de la izquierda toma el estado y `nombreEstado`
  releídos (`ClienteJson` avisa de `estado`, `EsNulo`, `TextoEstadoNulo` y `colorEstado`), sin tocar `clienteActivoDTO`: ni se pierde
  la selección ni se recarga la ficha.
- Tests: ViewModels.Tests `ClienteComercialNulosTests`.

### Plantilla de venta: Ganavisiones, lo que hay en el almacén y lo que viene de camino (NestoAPI#938, novedad 1734, 29/12/26)
- `StockAlmacenDTO.disponibleEnAlmacen` / `disponibleDeCamino` (Integer?, suman `cantidadDisponible`): solo vienen en la lista de regalos;
  Nothing en la plantilla normal y con una API anterior, que se pintan como siempre («ALG:1»). Con algo de camino, «ALG: 0 (+1 de camino)».
  Una sola función para productos y regalos: `StockAlmacenDTO.TextoPorAlmacen`.
- El regalo mira SIEMPRE el disponible (`LineaRegalo.DisponibleTotal`), no el stock físico: textos «1 und. de camino», «4 und. disponibles
  (1 de camino)» y los colores. Lo que viene de camino sale en verde: se puede elegir. Con stock físico pero todo reservado, «Sin stock».
- Tests: PlantillaVentaTests `GanavisionesTests` (región NestoAPI#938).

### Novedades: invitados a una sugerencia privada (NestoAPI#936, 29/12/26)
- `SelectorInvitadosNovedades` (`ControlesUsuario/Dialogs/NovedadesInvitados.cs`) es EL selector: bajo la casilla «Privada» del cuadro
  de sugerir (`InvitadosSugerencia`) y en la propia sugerencia con «Invitados…» (`NovedadItem.SelectorInvitados`). Una sola plantilla XAML.
- Quién puede cambiarlos lo decide la API (`PuedeCambiarInvitados`), no Nesto. Con una API anterior o sin su tabla no hay a quién invitar
  (`LeerInvitables` vacía) y no se ve nada; sin invitados se manda lo de siempre (`SugerirPrivada`).
- `CambiarInvitados` manda la lista COMPLETA: no se guarda hasta que los de ahora están marcados (si no, se quitarían todos). El invitado
  que ya no es mencionable sigue saliendo para poder quitarlo.
- Tests: ControlesUsuario.Tests `NovedadesInvitadosTests` (con captura `novedades-invitados.png` en %TEMP%).

### Plantilla de venta: «Ampliar en el presupuesto» (sugerencia 1693, Marta; decisión de Carlos 15/12/26)
- Con «¿Crear como Presupuesto?» marcada, el desplegable de ampliar enseña SOLO presupuestos; sin marcar, SOLO pedidos. Nunca mezclados.
- `IPlantillaVentaService.CargarListaPendientes(empresa, cliente, presupuestos)`: con presupuestos añade `&presupuestos=true` a
  `GET api/PlantillaVentas/PedidosPendientesDetalle` (sin él, la URL de siempre: `PlantillaVentaService.UrlPendientes`). La API los da
  del más reciente al más antiguo (tope 50) con `EsPresupuesto` (NestoAPI 26f9d8ed). `PedidoPendientePlantilla.ParaAmpliar`: con
  presupuestos, solo lo que trae `EsPresupuesto` (una API anterior ignora el parámetro y devolvería pedidos: se descartan); con pedidos,
  lo que mande la API tal cual, aunque alguno traiga `EsPresupuesto` (presupuesto con líneas ya en curso con picking: ahí mandan las
  líneas). Sin repetidos y con «Pedido nuevo» / «Presupuesto nuevo» al final.
- Unir un presupuesto sobre un pedido: la API da un 400 claro de usted (sin código de validación) y se enseña tal cual, sin «¿de todos modos?».
- Al cambiar la casilla (`AlCambiarPresupuestoParaAmpliar`): se quita la elección al momento, el desplegable se queda solo con la opción
  de no ampliar y se vuelve a pedir la lista (`CargarListaParaAmpliarAsync`: manda la última petición por versión; no se repite la ya
  pedida para el mismo cliente y tipo). Si la elegida ya no está, se queda en «nuevo». Etiqueta y botón: `TextoAmpliarEn` y `TextoNoAmpliar`.
- El diálogo de pendientes al elegir cliente (`ComprobarPendientesAsync`) sigue igual y solo con pedidos: con la casilla ya marcada no sale.
- Al grabar (`CrearPedidoAsync`): `PedidoPendientePlantilla.MotivoNoSePuedeAmpliar` antes de nada (por la lista) y otra vez en la rama de
  ampliar con las líneas que se mandan y las del pedido leído de la API (`EsPresupuestoPorLineas`: alguna -1..1 = pedido; si no, alguna -3
  = presupuesto). El número a ampliar se fija al entrar en la rama (`pedidoAAmpliar`). Los textos de la ampliación dicen «presupuesto»
  (fechas distintas, «¿Desea ampliar el presupuesto de todos modos?», «Presupuesto no válido», aviso del modo de entrega).
- Lo demás que se dispara al ampliar, con un presupuesto: el modo de entrega pasa al del presupuesto (como con un pedido); el pedido en
  preparación no aplica (un presupuesto no tiene picking); las muestras de Algete ya no miraban los presupuestos; el pago a plazos al
  terminar dice, como al ampliar un pedido, que solo se ofrece al crear uno nuevo; los portes no dependen de lo elegido.
- Tests: PlantillaVentaTests `PresupuestosAmpliarPlantillaTests`.

### Agencias › Incidentados: botón «Excel» (sugerencia 1694, Aida, 15/12/26)
- Guarda en .xlsx los envíos que se ven: la vista por defecto de `listaIncidentados` (la de la rejilla), con el orden de la cabecera
  pinchada y el filtro si lo hubiera (`IncidentadosComoSeVen`). Mismas columnas y orden que la rejilla (`ColumnasExcelIncidentados`;
  «Al llegar» solo si la rejilla la enseña, `HayDecisionesIncidentados`). Fecha como fecha (sin hora, dd/mm/aaaa); C.P., teléfono,
  cliente y nº de envío como texto; pedido como número. Sin envíos, botón desactivado.
- El fichero se hace en Nesto, sin paquetes: `ControlesUsuario.Services.LibroExcelSencillo` (Office Open XML a mano con
  System.IO.Compression: texto en línea con formato «@», fechas con estilo, cabecera en negrita, autofiltro y cabecera fija). Para
  listados que ya están en pantalla; los informes de la API siguen viniendo hechos de la API.
- El diálogo de guardar es `IGuardadorFicherosDescarga` (en Descargas, «Incidentados aaaa-MM-dd.xlsx»); no se abre (no hay Excel en el
  escritorio remoto): se dice dónde se ha guardado.
- Tests: ControlesUsuario.Tests `LibroExcelSencilloTests` y ViewModels.Tests `AgenciasViewModelExcelIncidentadosTests`.

### Agencias: envío «Perdido por la agencia» y pestaña «Perdidos» (gemela de NestoAPI, encargo de Carlos 17/12/26)
- Regla: la factura del cliente no se toca; se repone sin facturar (nota de entrega) y el coste va a GASTO, a la cuenta de cada agencia.
  A la agencia NO se le reclama (Carlos, 17/12/26 14:00: no pagan nunca): nada de reclamada/aceptada/rechazada, máximo ni texto para la
  agencia. El coste solo lo ve quien la API diga con `VeCoste` (Dirección e Informática): sin él, ni importe, ni título, ni hueco, ni
  «0,00 €» (líneas, total, rejilla y Excel); la cuenta sí se nombra, sin importe. La lógica es de la API; Nesto solo enseña y pregunta.
- Botón «Perdido por la agencia…» en Incidentados y Retrasados (`RegistrarPerdidoCommand`, envío de `envioActual`): `GET
  api/EnviosAgencias/{id}/Perdido`; con `PuedeRegistrar = false`, su `MotivoNoPuede`. Diálogo `PerdidoAgenciaDialog`: «Volver a
  mandárselo» (por defecto, con la frase fija «La factura del cliente no se toca…») o «El cliente ya no lo quiere: abonárselo», líneas
  con cantidad editable (sin cambiarlas, sin `Lineas` en el POST = todas; «Disponible» solo al reponer), la cuenta de gasto, el recibo que
  se retiene (casilla), avisos y motivo obligatorio. Ensayo; si trae avisos, confirmación (por defecto «No»); luego el de verdad, el
  mensaje con la nota de reposición y `RefrescarEnvioTrasGestion`.
- Pestaña «Perdidos» (`tabPerdidos`), un registro: fecha, agencia, pedido, cliente, nombre, reposición (`EstadoReposicion`), asiento,
  usuario, motivo, envío y «Coste» al final solo con `VeCoste` (`HayCostePerdidos`). Se carga al entrar y con «Actualizar lista» (sin
  temporizadores); «Ver también los ya entregados» (sin marcar, `soloAbiertos=true` = reposición sin entregar). Botones «Ha aparecido…»
  (según `PuedeAparecer`; `AparecidoEnvioPerdidoDialog` con las tres opciones en claro y, con «La caja ha vuelto al almacén», las líneas y
  cantidades que han vuelto, por defecto todas: sin cambiarlas no se manda `Lineas`; las líneas salen de la fila o, si no las trae, de
  `GET …/Perdido`; ensayo y confirmación) y «Excel» (mismo núcleo `ExportarEnviosExcel`). Devueltos no se ha tocado.
- Primer corte de la API: «abonárselo» y «La caja ha vuelto al almacén» solo con `PuedeAbonar` (preparación) y `PuedeHaVuelto` (fila)
  a true. A false, la opción deshabilitada con `MotivoNoPuedeAbonar`/`MotivoNoPuedeHaVuelto` debajo en gris; sin el campo, también
  deshabilitada con «Todavía no se puede hacer desde aquí: hágalo como hasta ahora.» (`FormatoPerdidos.MotivoNoPuede`).
- Segundo corte de la API (17/12/26): «La caja ha vuelto al almacén» ya se hace (entra el stock pendiente de ubicar y se deshace el
  coste) cuando la fila trae `PuedeHaVuelto = true`, pero solo la caja ENTERA: la rejilla enseña lo que entra y no se puede cambiar, y
  `PuedeAceptar` es false si cambiaran las cantidades (la API daría 400). Ensayo y confirmación como antes; el mensaje de la API no lleva
  importes. «Abonárselo» sigue deshabilitado (la API da `PuedeAbonar = false` con su motivo).
- Servidor sin el endpoint (404 de ruta) o sin el script (503 `SIN_SCRIPT`): mensaje de usted (en la pestaña, sin diálogo de error) y el
  resto de la ventana igual. Todos los campos del JSON son opcionales (`Fecha`/`FechaRegistro`; `Lineas` de la fila como lista o como
  JSON en una cadena; `Facturas` como textos u objetos).
- Código: `ControlesUsuario/Services/EnviosPerdidos.cs` (modelos, `ServicioEnviosPerdidos`, `GestorEnviosPerdidos` con los pasos y
  diálogos), los dos diálogos en `ControlesUsuario/Dialogs`, `Nesto.ViewModels/AgenciasViewModel.Perdidos.vb` (partial) e
  `IAgenciaService.EnviosPerdidos`. Tests: ControlesUsuario.Tests `EnviosPerdidosTests` y ViewModels.Tests `AgenciasViewModelPerdidosTests`.

### Menú lateral: «Favoritos» arriba del todo (sugerencia 1759, Laura; OK de Carlos 22/12/26)
- Como el «Acceso rápido» del Explorador: grupo «Favoritos» (estrella) el primero del menú lateral, solo si hay alguna favorita que
  el usuario pueda usar, con una COPIA de cada entrada en el orden en que se fijó (la última, abajo); la entrada sigue en su sitio.
- Se añade y quita con el menú contextual de la entrada (botón derecho, tecla de menú o Mayús+F10): «Añadir a favoritos» / «Quitar
  de favoritos», también desde la copia. Un único `ContextMenu` con el estilo de Windows (no el de WPF-UI: ver el popup de informes).
- Lógica en `Infrastructure/Menu/FavoritosMenu.cs` (C# puro; `ConmutadorNavegacionLateral.Favoritos`); el panel
  (`PanelNavegacionLateral.vb`) solo pinta. Se guarda por usuario en `NavegacionLateralFavoritos`: NO el texto sino la huella de la
  CLAVE «Pestaña › Grupo › Botón» (FNV-1a plegado a 6 hex; Valor es char(162) varchar: la clave entera solo dejaría 3-4), separadas por
  «;», como mucho 20. Huella que ya no casa: no se pinta, se conserva mientras quepa y es lo primero que se tira. Sin permiso
  (`Mostrar` false): oculta también en «Favoritos».
- Fila «(defecto)» = '': `Scripts_Sugerencia1759_FavoritosMenu.sql`. Sin ella (o sin poder leer): ni favoritos ni menú contextual.
- Tests: Infrastructure.Tests `FavoritosMenuTests` (huella estable y sin choques en el mapa) y Nesto.Tests `PanelNavegacionLateralTests`
  (`Favoritos_…`, con captura `panel-lateral-favoritos.png` en %TEMP%). «Buscar pantalla» (Ctrl+K) no cambia.

### Campana: una pregunta ya contestada no enseña botones (envío 252868, 30/12/26)
- Al abrir el panel se lee en la API si está contestada (`IBuzonNotificacionesService.LeerEstadoSolicitud`; los tipos, en
  `SolicitudesNotificacion`) y, con él abierto, lo dice `notificacionResuelta`: sale «Autorizada por X a las HH:mm». Si no se puede saber, salen
  los botones como siempre. **Un tipo nuevo que pregunte algo** va en `SolicitudesNotificacion` y, si hace falta, en
  `TextosSolicitudNotificacion`. El aviso de dato mal en la ficha no tiene dónde leerse en la API.

### Contabilidad › «Diario»: asientos manuales (Nesto#669, 29/12/26)
- Sustituye al «Diario Contable» de Nesto viejo. En `Modulos/Cajas` (`DiarioContableView`), contra `api/DiarioContable`. El botón (cinta y
  menú lateral) solo sale si `GET …/PuedeUsar` da true: de momento solo Carlos (parámetro `Contabilidad.UsarDiario`, script en NestoAPI).
- **Empresa** (30/12/26): se elige arriba, antes del diario (`SelectorEmpresa`, que ahora da también su lista en `Empresas`). Entra en la del
  usuario; al cambiar se leen los diarios, las líneas y los códigos de la nueva y, si algo falla o no se quiere perder lo que no se ha podido
  guardar, se queda en la de antes. Si no es la del usuario, el nombre sale en naranja; también lo dice la confirmación de «Contabilizar».
- Abre en `DiarioPorDefecto` del usuario. Siempre hay una línea en blanco al final que hereda de la anterior (ni cuenta, ni contrapartida,
  ni importes) y no cuenta hasta que se escribe en ella. Cada línea se guarda al salir de ella, una petición a la vez por línea; si no se
  puede, se queda con ✗ y su motivo. Contabilizar: guarda, comprueba (ensayo), confirma y manda los números y versiones de lo que hay en
  pantalla; si el diario ha cambiado, el servidor no contabiliza y no se puede forzar.
- Teclas: Mayús+> (`TecladoRejilla.MayusMayorCopiaDeArriba`, también en la factura de proveedor y en el pedido de compra) trae a la celda lo
  de la línea de encima y se queda escribiendo; F9 cuadra el asiento; F5 actualiza; Ctrl+C la celda (o las líneas enteras, con cabeceras, si se eligen por la izquierda);
  Ctrl+Mayús+C las líneas de las celdas elegidas; Ctrl+V una celda, o varias filas con vista previa; Supr vacía la celda o borra las líneas
  enteras; doble clic en una fecha, una fecha para todas. Importes con operaciones («100+21»).
- Una línea que viene con el asiento a 0 o vacío (diarios predefinidos de Nesto viejo) se numera al abrir solo en pantalla (`NumeradaAlAbrir`): se
  guarda al editarla, con las de su asiento, o al comprobar. Lo que le pasa a cada línea con ✗ sale siempre arriba (`MotivosLineas`).
- Reglas puras en `Models`: `ReglasDiario` (cuadre, numeración, herencia, F9, repetir), `CamposDiario` (LA lista de columnas: rejilla,
  copiar, pegar y cabeceras de Excel), `PegadoDiario`, `OperacionesImporte` y `LineaDiarioItem`. **Una columna nueva** va en `CamposDiario`,
  `LineaDiarioItem`, `LineaDiarioModel` y la vista, con su clave en `SortMemberPath` (lo comprueba un test).
- La rejilla escribe en la línea al salir de la CELDA (`CellEditEnding` con `UpdateSource`): por defecto WPF espera a salir de la fila.
- Las columnas mostradas no se recuerdan (no hay mecanismo común para hacerlo).
- Tests: CajasTests `ReglasDiarioTests` y `DiarioContableViewModelTests` (con la ventana de verdad en un hilo STA).

### Atajos en los campos de fecha: `AtajosFechaBehavior` (Nesto#669, 29/12/26)
- «D» o «H» hoy, «+3»/«-1» días desde hoy, «15» día 15 de este mes, «1503» 15 de marzo de este año, «150326» con año. En `ControlesUsuario`:
  `AtajosFecha` (puro) y `AtajosFechaBehavior`, para un `DatePicker` o un `TextBox`. Hoy solo lo usa el Diario. Para ponerlo en otro campo:
  `<DatePicker SelectedDate="{Binding Fecha}"><i:Interaction.Behaviors><behaviors:AtajosFechaBehavior/></i:Interaction.Behaviors></DatePicker>`.
  En un `DataGrid`, en el `TextBox` de la plantilla de edición de la columna (se empieza a editar al escribir).
- `AutocompleteBehavior` busca también clientes y proveedores por nombre (`TipoBusqueda="Cliente"` / `"Proveedor"`); con un número no sugiere.

## Configuration

- Connection strings and API endpoints configured in App.config
- Prism module catalog defined in application bootstrapper
- Regional settings for XAML binding

## Recent Changes

Recent work includes:
- TDD refactoring of DetallePedidoViewModel to add ClienteCompleto property
- Addition of origen and contactoCobro field initialization
- Tests for customer complete information propagation

## Common Issues

1. **MSB4803 Error**: Requires MSBuild, not dotnet CLI
2. **Mixed Framework References**: .NET 8 test projects referencing .NET Framework 4.8 projects may show warnings
3. **VB.NET nullable warnings**: Legacy code may have BC42105 warnings - these are acceptable for legacy code

## Versionado y publicación (ClickOnce)

**REVISAR SIEMPRE antes de hacer push a Nesto.**

- Versión actual en producción: **1.9.4.x** (la última cifra la incrementa ClickOnce automáticamente al publicar)
- La cuarta cifra (ej: 191 → 192) se incrementa sola con cada publicación. No hay que hacer nada.
- La tercera cifra (ej: 1.9.4 → 1.9.5) es un cambio **manual y conceptual** que debemos decidir nosotros:
  - **No incrementar** si son solo bugs corregidos o cambios menores (dejar que ClickOnce incremente la cuarta)
  - **Incrementar a 1.9.5.0** si hay funcionalidad nueva visible para el usuario o cambios significativos
- Al hacer push, evaluar si los commits incluidos justifican subir la tercera cifra y, si es así, actualizar la versión en las propiedades del proyecto antes de publicar
