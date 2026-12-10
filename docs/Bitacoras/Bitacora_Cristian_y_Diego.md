# Bitácora — Pareja 2 (Diego y Cristian)

Módulos de la pareja según las normas del equipo: validadores, clientes, trabajadores, extras, caducidad de reservas, estadísticas en Cassandra y demostración E2E.

---

## Tarea: clientes y documentos de identidad (Cristian)

> **Fecha de registro:** 29/11/2026 · **Ramas:** `feature/clientes/*` (PR #6, fusionado) y `feature/clientes/cierre` (PR #8, fusionado) · **Estado:** implementado, probado y documentado (pendiente de cierre `409` completado el 05/12 en PR #17).

### Alcance y requisitos que cubre

| Requisito | Qué cubre |
|---|---|
| **RF-13** | Alta, consulta, modificación y baja lógica de clientes. Mayoría de edad y recargo de conductor joven, en el modelo |
| **RF-14, RF-15** | Tres documentos opcionales (DNI, NIE y pasaporte); debe venir al menos uno |
| **RF-16, RF-17, RF-18** | Validadores de DNI, NIE y pasaporte con sus algoritmos de control |
| **RF-20** | Validadores reutilizables y probados aparte, con los ejemplos del enunciado |
| **RF-46** | Matriz de permisos de los endpoints de clientes |
| **CU-19** | El cliente pide su propia baja: lógica, no puede volver a entrar y el administrador ve el histórico |

### Qué se ha hecho

- **Validadores de documentos** (`Validators/Documentos`): DNI, NIE y pasaporte (MRZ, pesos 7-3-1).
- **DTOs, validadores de alta y modificación, mapper, repositorio, servicio y controlador** de clientes, con el patrón Controlador → Servicio → Validador / Repositorio y `Result<T, DomainError>`.
- **Registro en DI** con `ClientesConfig.AddClientes()`: una sola línea en `Program.cs`.
- **Pruebas del controlador** con `WebApplicationFactory<Program>` contra PostgreSQL real (Testcontainers).
- **Swagger:** códigos de respuesta (`ProducesResponseType`) y comentario XML en los cinco endpoints.
- **Bruno:** carpeta `4 - CLIENTES` con 25 peticiones, en el formato de la colección del equipo.
- **Memoria:** `doc/Clientes-Memoria.md`, con reglas de negocio, matriz de permisos, endpoints y 17 decisiones.

### El porqué: decisiones principales

Cada una, con su justificación y la alternativa descartada, está en `doc/Clientes-Memoria.md`, apartado 7. Las más importantes:

- **Baja lógica filtrada en el repositorio y no con `HasQueryFilter` (D6):** el `DbContext` es compartido con Usuarios y un filtro global haría que `AuthService` viera libre el DNI de un cliente de baja.
- **Los duplicados cuentan a los clientes de baja (D7):** el índice único de la base de datos también los cuenta; ignorarlos daría un 500 al insertar.
- **El servicio no conoce los roles (D8):** los permisos los decide el controlador con `[Authorize]` y `User.IsInRole`.
- **Algoritmos de documentos con construcciones básicas (D3):** no aparecen en el material del profesor y se escriben solo con `for`, `if` y `int.TryParse`.
- **Las pruebas del controlador y Bruno siguen el patrón del equipo (D16, D17):** declarado porque no está en el material del profesor.

### Errores y conflictos encontrados, y solución

| Problema | Solución |
|---|---|
| La rama de usuarios no compilaba: `using` sobrante en `RedisCacheStore.cs` (`CS0104`) y otro que faltaba en `Program.cs` (`CS1061`) | Rama `feature/clientes/arreglo-compilacion` con los dos arreglos. Al traer `dev` ya venían corregidos |
| La API rechazaba todos los tokens (`invalid_token`): `IdentityModel` en dos versiones (8.23.0 y 8.0.1) | Se detectó en la verificación local fijando 8.23.0; `dev` ya lo trae resuelto |
| Construcciones de C# que no están en el material del profesor (`switch` como expresión, patrones `is`, aritmética de caracteres, `IndexOf`, `DateOnly.FromDateTime`...) | Auditoría con `grep` en su material y commits nuevos de `refactor:` y `test:`, sin reescribir lo subido |
| El controlador solo dejaba dar de baja al administrador, y CU-19 dice que la pide el propio cliente | `fix: permitir que el cliente pida su propia baja` |
| Rider dejó preparado un fichero vacío, tocó el `.csproj` y creó un test con el nombre mal | `git add` por nombre, `git restore` del `.csproj` y renombrado antes de commitear |
| Un mensaje de commit llevaba un dato que no le correspondía | Corregido antes de subir, reconstruyendo los commits con una rama de respaldo y `cherry-pick` |
| El alta propia (`/api/auth/signup`) pasó a devolver 201 en lugar de 200 tras un cambio de la base | Ajustada la prueba del controlador a 201 |
| La punta de `dev` (`930fd27`) no compila: `Reserva.cs` usa `LineaReserva` y `CambioEstadoReserva`, que no están en `dev` | El cierre se hizo sobre `221c420`, el último commit que compila. Avisado al grupo |

### Pruebas (fase Clientes)

| Qué | Casos | Tipo |
|---|---|---|
| Validadores de DNI, NIE y pasaporte | 73 | Unitarias |
| Validadores de alta y modificación | 64 | Unitarias |
| Mapper, servicio (Moq) y reglas de edad | 46 | Unitarias |
| Repositorio contra PostgreSQL real | 28 | Integración |
| Controlador con `WebApplicationFactory` y PostgreSQL real | 26 | Integración |
| **Total** | **237** | 183 unitarias y 54 de integración, todas en verde |

Además, el 21/11 se recorrió la API real con unas 35 peticiones (permisos por rol, "solo lo suyo", duplicados, baja lógica y CU-19), todas con el resultado esperado.

---

## Actualización de Cristian (`Cristian-1990`): cierre de clientes, extras y Demo-Alex

> **Fechas:** 05/12/2026 – 09/12/2026 · **PRs fusionados en `dev`:** PR #6, PR #8, PR #16, PR #17 y PR #29 · **Estado:** completado, probado y fusionado.

### Qué se ha hecho desde el 29/11

- **PR #17 (`feature/clientes/pruebas-409`, 05/12, `+159 / -25`, 4 archivos) — Cierre definitivo de Clientes (`CU-19`):** una vez integrado el módulo de reservas, se añadieron las pruebas unitarias (`ClienteServiceTests`) y de integración (`ClientesIntegrationTests`) del bloqueo `409 Conflict` al intentar dar de baja a un cliente con reservas vivas, se ajustó la petición `[031]` de la carpeta Bruno `4 - CLIENTES` y se actualizó `doc/Clientes-Memoria.md`. Con esto se cerraron los pendientes abiertos el 29/11.
- **PR #16 (`feature/pruebas-extra`, 05/12, `+4.510 / -0`, 27 archivos) — Módulo completo de Extras (`RF-24`):** desarrollo íntegro del CRUD de suplementos opcionales: modelo `Extra`, `ExtraSeeder`, migración EF Core `20261205140038_AddExtras`, DTOs, validadores (`CreateExtraValidator`, `UpdateExtraValidator`), `ExtraMapper`, `ExtraRepository`, `ExtraService`, `ExtraError`, `ExtraController`, `ExtraConfig` y su registro en `Program.cs`. Incluye la corrección de reactivación al restaurar un extra (`2f26177`) y batería completa de pruebas (validadores, mapper, servicio, repositorio y controlador).
- **PR #29 (`feature/demo-alex`, 09/12, `+1.975 / -0`, 52 archivos) — Colección Bruno `Demo-Alex` para la presentación oral:** creación de una colección E2E narrativa dividida en `0 - SESIONES`, `1 - ALEX Y LA FINAL` (recorrido completo de un cliente joven de 23 años desde el registro y búsqueda hasta la reserva con seguro/extra, pago, recogida, devolución y valoración) y `2 - ERRORES` (demostración en vivo de reglas de negocio, validaciones y permisos).

---

## Apartado de Diego (`ByDiegox78`): trabajadores, caducidad de reservas, Cassandra y memoria

> **Fechas:** 21/11/2026 – 09/12/2026 · **PRs en `dev`:** PR #7, PR #13 (cerrado) → PR #15 y contribución en PR #21 · **Estado:** completado, probado y fusionado.

### Alcance y requisitos que cubre

| Requisito | Qué cubre |
|---|---|
| **RF-12, CU-18, RF-46** | Gestión completa de trabajadores (Operaciones, Mecánico y Responsable) y enlace con la oficina única para impedir la baja del responsable activo |
| **RF-40, CU-06** | Caducidad automática de reservas pendientes tras 30 minutos sin pago mediante servicio y worker desacoplado del reloj |
| **RF-43 a RF-45** | Persistencia y consulta de estadísticas precalculadas y eventos históricos en Apache Cassandra 5.0 |
| **RNF-06, RNF-07** | Datos semilla, seguimiento del tablero Kanban en Trello y uso responsable de IA en la Memoria Técnica Global |

### Qué se ha hecho (por Pull Request)

- **PR #7 (`feature/users/trabajador-service`, 24/11, `+2.268 / -2`, 22 archivos) — Módulo completo de Trabajadores:** implementación de `CreateTrabajadorDto`, `UpdateTrabajadorDto`, `TrabajadorResponseDto`, validadores (`TrabajadorValidator`, `CreateTrabajadorValidator`, `UpdateTrabajadorValidator`), `TrabajadorMapper`, `TrabajadorRepository` (enlazado con la oficina única para proteger al responsable, `d8bf0c2`), `TrabajadorService`, `TrabajadorController` y registro en `DatabaseConfig`/`IdentityConfig`. Respaldado por pruebas unitarias y de integración (`TrabajadorTest`, `TrabajadorDto`, `CreateTrabajadorValidatorTest`, `TrabajadorRepositoryTest`, `TrabajadorServiceTest` y `TrabajadorControllerTest`).
- **PR #13 (cerrado) → PR #15 (`feature/reserva-caducidad`, 04/12, `+677 / -1`, 8 archivos) — Caducidad automática de reservas:** desarrollo de `IReservaCaducidadService`, `ReservaCaducidadService`, el servicio en segundo plano `ReservaCaducidadWorker`, su registro en `ReservaConfig`, pruebas unitarias del servicio y del worker (`ReservaCaducidadServiceTests`, `ReservaCaducidadWorkerTests`) e integración en `ReservasYPagosIntegrationTests`. *(El PR #13 se cerró para terminar de pulir el flujo antes de integrarlo limpio en el PR #15).*
- **PR #21 (`feature/cassandra`, 07/12, commit `da899ba`, `+651 / -0`, 2 archivos) — Repositorio de Estadísticas en Cassandra:** implementación de `EstadisticasRepository` (337 líneas) sobre el keyspace `alquiler_vehiculos` y su batería de pruebas de integración `EstadisticasRepositoryTest` (314 líneas).
- **Documentación final (09/12):** redacción de las tablas de datos semilla (`8.5`), seguimiento del tablero Kanban en Trello (`12.4.2`) y uso responsable de herramientas de IA (`13.3`) para la Memoria Técnica Global.

---

## Resumen de cierre — Pareja 2 (09/12/2026)

| Integrante | PRs fusionados | Entregables principales | Commits en `dev` |
|---|---|---|---:|
| **Cristian (`Cristian-1990`)** | PR #6, #8, #16, #17, #29 | Validadores DNI/NIE/Pasaporte, módulo de Clientes (`CU-19`, cierre 409), módulo de Extras (`RF-24`), base Testcontainers, `Clientes-Memoria.md` y colección Bruno `Demo-Alex` (52 peticiones) | 52 |
| **Diego (`ByDiegox78`)** | PR #7, #15 (+ `da899ba` en PR #21) | Módulo de Trabajadores (`RF-12`, `CU-18`) con 6 suites de tests, servicio y worker de caducidad de reservas (`RF-40`, `CU-06`), `EstadisticasRepository` en Cassandra con tests de integración y apartados de la Memoria Global | 16 |