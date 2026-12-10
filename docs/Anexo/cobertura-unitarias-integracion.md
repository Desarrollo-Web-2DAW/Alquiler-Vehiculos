# Cobertura de unitarias e integración

## Medición reproducible

Desde la raíz, con Docker Desktop arrancado:

```powershell
./scripts/coverage.ps1
```

El script ejecuta la solución, recoge la cobertura del host y de las pruebas de
almacenamiento en Linux y combina **solo los XML de esa ejecución**. El informe
queda en `Alquiler-Vehiculos/coveragereport/index.html` y se abre automáticamente.
Los resultados se guardan en una subcarpeta única de `Alquiler-Vehiculos/TestResults`.
El objetivo vigente es **al menos el 80 % de líneas en el informe combinado** de unitarias
e integración; no es la media de porcentajes de informes individuales, ni cobertura
E2E. Un mismo archivo ejecutado por varias suites debe combinarse, no sumarse.

El script usa `dotnet test --collect:"XPlat Code Coverage"` sin aplicar
`coverage.runsettings`, igual que el comando manual: no añade exclusiones.
Las pruebas nuevas no requieren paquetes adicionales ni cambios en producción.

El script llama a `scripts/check-coverage.ps1`: exige el 80 % comparando los
recuentos exactos, sin aprobar un 79,99 % por redondeo. Si los tests fallan o se
cancelan, no se considera aprobada la comprobación de cobertura.

### Discrepancia del informe histórico

El HTML de `Alquiler-Vehiculos/coveragereport/index.html` generado a las 01:24
del 10/12/2026 mezcla **20 XML**, con 23.877 líneas computables y un 74,4 %.
El XML más reciente, `TestResults/a124ca0a-ee6c-4b14-b098-435bde2a2f0a/coverage.cobertura.xml`,
contiene 17.287/20.275 líneas cubiertas (85,26 %). ReportGenerator, al consolidar
sus clases por archivo, muestra **17.464/20.511 = 85,14 %** (85,1 % en HTML).
El informe separado está en `Alquiler-Vehiculos/coveragereport-actual/index.html`.
Se ha generado únicamente desde ese XML, sin aplicar filtros ni exclusiones.
Esto comprueba la cobertura registrada; por sí solo un XML no acredita que toda
la suite terminase sin errores. Los 43 tests nuevos sí se ejecutaron correctamente.

No mezclar `TestResults/**/*.xml` de varias fechas: el denominador puede incluir
archivos/versiones antiguos que ya no representan el código actual.

## Escenarios añadidos

- `Unit/Controllers/EstadisticasControllerTests.cs`: rankings, límites 1/100,
  periodos y fechas inválidos, consultas históricas y procesamiento manual.
  Comprueba que las peticiones inválidas no llegan al servicio.
- `Unit/Controllers/ValoracionesControllerTests.cs`: creación con ubicación de la
  reserva, actualización, borrado, consulta, errores de dominio y rechazo de
  escrituras sin `cliente_id` válido. Distingue el perfil de cliente de Identity.
- `Integration/Data/Seed/OperativaSeederTests.cs`: PostgreSQL 17 real con
  Testcontainers, dos bases aisladas y migraciones de ambos contextos. Comprueba
  reservas, líneas, pagos cifrados recuperables, historial, partes y eventos;
  póliza básica existente/ausente, idempotencia y ausencia de personas activas o flota.
  Las comprobaciones de persistencia utilizan contextos nuevos.

Las pruebas siguen AAA y NUnit/FluentAssertions. Las unitarias verifican las
interacciones de Moq con `Verify` y `Times`; la integración utiliza repositorios
de datos reales y el cifrado real, sin sustituir PostgreSQL por InMemory.

## Referencias consultadas

Modelo de organización y pruebas del profesor:

- [UD02, ProductoServiceTests](https://github.com/joseluisgs/DesarrolloWebEntornosServidor-02-2026-2027/blob/main/soluciones/10-ProductosTest/ProductosTest.Test/Services/ProductoServiceTests.cs):
  preparación con `SetUp`, AAA, éxito/error con Result y verificaciones Moq.
- [UD03, ProductosControllerTests](https://github.com/joseluisgs/DesarrolloWebEntornosServidor-03-2026-2027/blob/main/soluciones/03-ProductosFormularios/ProductosWeb.Test/Controllers/ProductosControllerTests.cs):
  llamada directa al controlador y comprobación del resultado y las validaciones.
  Se adapta a resultados HTTP de API, no a vistas MVC.
- [UD02, integración de productos](https://github.com/joseluisgs/DesarrolloWebEntornosServidor-02-2026-2027/blob/main/soluciones/23-ProductosCQRS/ProductosTest.Test/Services/ProductoServiceTests.cs):
  servicios reales, preparación y limpieza de datos, liberación de contenedores.
- [UD02, IntegrationTestBase de Cassandra](https://github.com/joseluisgs/DesarrolloWebEntornosServidor-02-2026-2027/blob/main/soluciones/26-ProductosCassandra/ProductosCassandra.Test/IntegrationTestBase.cs)
  y sus tests de repositorio: contraste con la integración analítica existente.
- [UD02, 28-testing.md](https://github.com/joseluisgs/DesarrolloWebEntornosServidor-02-2026-2027/blob/main/28-testing.md),
  apartados 28.5–28.10 y 28.13–28.14.
- [Despliegue 06, unitarias](https://github.com/joseluisgs/DespliegueAplicacionesWeb-06-2025-2026/blob/master/02-Pruebas-Unitarias.md),
  2.1, 2.3 y 2.4.2: AAA, NUnit/Moq, Coverlet y ReportGenerator.
- [Despliegue 06, integración](https://github.com/joseluisgs/DespliegueAplicacionesWeb-06-2025-2026/blob/master/03-Pruebas-Integracion.md),
  3.1 y 3.3: PostgreSQL real, aislamiento y ciclo de vida.
- [Despliegue 07, CI](https://github.com/joseluisgs/DespliegueAplicacionesWeb-07-2025-2026/blob/master/02-Integracion-Continua-CI.md),
  2.3–2.4: ejecución de pruebas e informes como artefactos. No se publica ningún artefacto.

El intento de consultar los tests de `LSPlaura/FunkoApiProyecto` en `dev` mediante
la API de GitHub devolvió **404**; no ha sido posible contrastarlos. La skill
`tests-daw` se ha usado después de las referencias como lista de comprobación de
AAA, aserciones, Verify/Times, aislamiento, persistencia real y ejecución.
