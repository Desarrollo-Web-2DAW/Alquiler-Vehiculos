# Bitácora — Pareja 2 (Diego y Cristian)

Módulos de la pareja según las normas del equipo: validadores, clientes y núcleo de reservas, pagos y concurrencia.

> Las tareas de reservas y pagos las registra Diego en su propio apartado.

---

## Tarea: clientes y documentos de identidad

> **Fecha de registro:** 29/11/2026 · **Ramas:** `feature/clientes/*` (PR #6, fusionado) y `feature/clientes/cierre` (PR #8) · **Estado:** implementado, probado y documentado; solo falta la baja con reservas vivas, que depende de reservas.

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

### Pruebas

| Qué | Casos | Tipo |
|---|---|---|
| Validadores de DNI, NIE y pasaporte | 73 | Unitarias |
| Validadores de alta y modificación | 64 | Unitarias |
| Mapper, servicio (Moq) y reglas de edad | 46 | Unitarias |
| Repositorio contra PostgreSQL real | 28 | Integración |
| Controlador con `WebApplicationFactory` y PostgreSQL real | 26 | Integración |
| **Total** | **237** | 183 unitarias y 54 de integración, todas en verde |

Además, el 21/11 se recorrió la API real con unas 35 peticiones (permisos por rol, "solo lo suyo", duplicados, baja lógica y CU-19), todas con el resultado esperado.

### Pendientes

- **Baja con reservas vivas (409):** depende del repositorio y el servicio de reservas. `ClienteError.ConReservasVivas` ya está preparado.
- **Ejecutar la colección de Bruno** con la API arrancada: aún no se ha lanzado.
- **Citar la fuente del pasaporte** (OACI Doc 9303) y mandar al profesor las dudas del apartado 12 de la memoria.
- **Concurrencia en clientes:** hoy gana la última escritura; el enunciado solo la exige en reservas (RF-30). Decidir con el grupo.
- **Pólizas y Extras:** pedido por Antoine, sin empezar.
