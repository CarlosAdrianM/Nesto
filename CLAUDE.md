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
- Plazo legal de 60 días (rama de la API sin mezclar a 01/12/26; DTO tolerante: `PlazoLegal` opcional, `GruposQueSuperanPlazoLegal` como
  JToken): el grupo con `PlazoLegal.Supera` sale en naranja con su `Texto`, NO se marca solo ni se deja marcar hasta «Facturar aunque supere
  los 60 días», que lo manda en `PlazoLegalAceptado`; antes de facturar, segunda confirmación que los enumera («Se avisará a Administración»).
- Facturar: confirmación (porDefectoNo) y una llamada por empresa con `GruposConfirmados` [{Clave, Huella}] (la empresa sin grupos marcados no
  se llama: lista vacía = 400) y la fecha de corte de la previa. Los facturados salen de la lista. De los `Saltados` solo se enseñan los
  grupos confirmados (los no marcados o excluidos vuelven como «No estaba entre los grupos confirmados»/«Excluido» y no se pintan); un
  confirmado saltado que no sea `PLAZO_LEGAL_SIN_ACEPTAR`, o un aviso «ya no está en el fin de mes», es huella cambiada: se dice, la lista
  queda desactualizada y no se puede volver a facturar sin «Actualizar».
- Guarda de doble ejecución: `Ocupado` se pone antes de las confirmaciones y deshabilita todo; la ventana no se cierra mientras.
- Flecos (01/12/26): la previa no trae la fecha de cada albarán (solo el número); no hay API para cambiar los plazos de pago de un grupo
  (se abre el pedido); los pedidos «Al completar el pedido» con parte servida no vienen aparte en la previa (la API los factura quitando y
  volviendo a poner MantenerJunto; solo avisa en `Aviso` de que al destino le quedan líneas sin servir). Tests en PedidoVentaTests
  (`FacturarFinDeMesDialogViewModelTests`, `ServicioFacturacionRutasFinDeMesTests`).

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
