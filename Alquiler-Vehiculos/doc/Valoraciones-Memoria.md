# Valoraciones — Documentación para la memoria

Material para la memoria final del proyecto sobre el módulo de valoraciones de vehículos (RF-29): qué se ha implementado, por qué se tomaron las decisiones técnicas, qué se corrigió durante la integración y qué comprueban los tests.

## 1. Resumen del módulo

Un cliente puede valorar el vehículo que ha usado en una reserva suya una vez finalizada. La valoración tiene una **puntuación de 1 a 5** y un **texto de 2 a 500 caracteres**. Las valoraciones de cada vehículo aparecen en el catálogo, en el listado, el paginado y el detalle por id o por matrícula (RF-29).

| Pieza | Fichero |
|---|---|
| Modelo | `Models/Valoraciones/Valoracion.cs` |
| DTOs | `Dto/Valoraciones/CreateValoracionDto.cs`, `UpdateValoracionDto.cs`, `ValoracionDto.cs` |
| Mapper | `Mappers/Valoraciones/ValoracionMapper.cs` |
| Validadores | `Validators/Valoraciones/CreateValoracionValidator.cs`, `UpdateValoracionValidator.cs` |
| Errores | `Errors/Valoraciones/ValoracionError.cs` |
| Repositorio | `Repositories/Valoraciones/IValoracionesRepository.cs`, `ValoracionesRepository.cs` |
| Servicio | `Services/Valoraciones/IValoracionService.cs`, `ValoracionService.cs` |
| Controlador | `Controllers/Valoraciones/ValoracionesController.cs` (`/api/valoraciones`) |
| Persistencia | `Data/Context/AppDbContextUsuarios.cs` y la migración `AddValoraciones` |
| Integración con el catálogo | `Services/Vehiculo/VehiculoService.cs` |

### Endpoints

| Método | Ruta | Quién | Respuesta correcta |
|---|---|---|---|
| `POST` | `/api/valoraciones` | Cliente dueño de la reserva | `201` con la valoración |
| `PUT` | `/api/valoraciones/{id}` | Cliente autor de la valoración | `200` con la valoración |
| `DELETE` | `/api/valoraciones/{id}` | Cliente autor de la valoración | `204` |
| `GET` | `/api/valoraciones/reserva/{reservaId}` | Usuario autenticado de la política Cliente | `200` con la valoración |
| `GET` | `/api/vehiculo`, `/api/vehiculo/paged`, `/api/vehiculo/{id}`, `/api/vehiculo/matricula/{matricula}` | Según cada endpoint del catálogo | El vehículo con su lista `valoraciones` |

## 2. Decisiones técnicas

### 2.1 Modelo sin navegabilidad

`Valoracion` solo guarda identificadores: `ReservaId`, `ClienteId` y `VehiculoId`. No incluye propiedades de navegación a `Reserva`, `Cliente`, `User` ni `VehiculoModel`.

```csharp
public record Valoracion {
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReservaId { get; set; }
    public string VehiculoId { get; set; } = string.Empty;
    public Guid ClienteId { get; set; }
    public int Puntuacion { get; set; }
    public string Texto { get; set; } = string.Empty;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
```

La navegación está pensada en un solo sentido: **de vehículo a valoraciones**. Quien consulta el catálogo (`GetAll`, `GetPaged`, `GetById`, `GetByMatricula`) recibe cada vehículo con sus valoraciones. Nadie necesita ir desde una valoración al vehículo completo, así que el modelo se queda pequeño y no arrastra relaciones al serializar ni al consultar.

### 2.2 El DTO de creación no pide el cliente

`CreateValoracionDto` solo lleva `ReservaId`, `Puntuacion` y `Texto`:

- **El cliente sale del JWT** (claim `cliente_id`), no del cuerpo de la petición. Así nadie puede valorar en nombre de otro cambiando un campo.
- **El vehículo sale de la reserva.** El servicio carga la reserva y copia su `VehiculoId` en la valoración. El cliente no puede valorar un vehículo distinto del que alquiló.

`UpdateValoracionDto` solo lleva `Puntuacion` y `Texto`: son lo único que se puede cambiar. La reserva, el cliente y el vehículo de una valoración no cambian nunca.

### 2.3 La valoración pertenece a la reserva

Casi todas las reglas de negocio giran en torno a la reserva:

- Solo se valora una reserva **Finalizada**.
- Solo la valora el **cliente que hizo la reserva**.
- Hay **una única valoración por reserva**.

En base de datos esto se garantiza con una FK `valoraciones.ReservaId → reservas.Id` y un índice único `UX_valoraciones_reserva`. Aunque el servicio compruebe antes si la reserva ya está valorada, el índice impide duplicados incluso si llegan dos peticiones a la vez.

Por eso la tabla está en **`AppDbContextUsuarios`** y no en `PostgreDbContext`: ahí viven `reservas` y `clientes`, y así las dos FK son reales y la base de datos protege la integridad.

### 2.4 La fecha la pone el servidor

`Fecha` no viene en ningún DTO. El servidor la fija a `DateTime.UtcNow`:

- al **crear** la valoración (valor por defecto del modelo);
- al **editarla** (el servicio la vuelve a poner a la fecha actual y el repositorio la guarda).

Así no llegan fechas erróneas ni futuras desde el cliente, y no hace falta validarlas. `CreatedAt` se mantiene como la fecha de alta y `UpdatedAt` registra la última modificación.

### 2.5 Quién puede valorar

El controlador usa la política `Cliente`, que admite los roles Cliente, Trabajador, Responsable y Admin. Pero para crear, editar o borrar hace falta además el claim `cliente_id`, que solo llevan los usuarios con perfil de cliente:

- **Sin token** → `401`.
- **Mecánico** (no entra en la política) → `403`.
- **Personal sin perfil de cliente** (Trabajador, Responsable, Admin) → `403`.
- **Cliente que no es el de la reserva o la valoración** → `403 VALORACION_FORBIDDEN`.

### 2.6 Una valoración por reserva: editar y borrar

- **Editar** no crea otra valoración. Se conserva el mismo `Id`, así que sigue contando como la única de la reserva.
- **Borrar** es posible porque la valoración es la parte dependiente: las FK con `Restrict` impiden borrar una reserva o un cliente que tenga valoraciones, no borrar la valoración. Una vez borrada, la reserva vuelve a quedar sin valoración y el cliente podría crear otra.

### 2.7 Dos validadores en lugar de uno

`CreateValoracionValidator` y `UpdateValoracionValidator` tienen hoy reglas casi iguales para puntuación y texto. Se mantienen separados a propósito:

- Validan DTOs distintos. El de creación además exige `ReservaId`, que no existe en la actualización.
- Si en el futuro cambia una regla solo al editar (por ejemplo, limitar cuántas veces o hasta cuándo se puede modificar), se toca un validador sin afectar al otro.

Reglas actuales:

| Campo | Regla | Mensaje |
|---|---|---|
| `ReservaId` (solo creación) | No vacío | «La reserva es obligatoria.» |
| `Puntuacion` | Entre 1 y 5 | «La puntuación debe estar comprendida entre 1 y 5.» |
| `Texto` | No vacío | «El texto no puede estar vacío.» |
| `Texto` | Mínimo 2 caracteres | «El texto no puede tener menos de 2 caracteres.» |
| `Texto` | Máximo 500 caracteres | «El texto no puede tener más de 500 caracteres.» |

`Texto` usa `CascadeMode.Stop`: con un texto vacío solo se devuelve el error de vacío, no también el de longitud mínima.

## 3. Errores

Todos los errores son `DomainError` y se traducen a HTTP con `ToHttpResult()`. El cuerpo es `{ code, message }`, y en las validaciones también `details` con los errores por campo.

| Error | HTTP | Código | Cuándo |
|---|---|---|---|
| `ValidationError` | 400 | `VALIDACION` | Datos del DTO no válidos (tabla del apartado 2.7) |
| `ValoracionError.ReservaNoEncontrada` | 404 | `RESERVA_NOT_FOUND` | Al crear, la reserva no existe |
| `ValoracionError.SinPermiso` | 403 | `VALORACION_FORBIDDEN` | La reserva o la valoración es de otro cliente |
| `ValoracionError.ReservaNoFinalizada` | 409 | `RESERVA_NO_FINALIZADA` | La reserva no está en estado Finalizada |
| `ValoracionError.ReservaYaValorada` | 409 | `RESERVA_YA_VALORADA` | La reserva ya tiene una valoración |
| `ValoracionError.NotFoundValoracion` | 404 | `VALORACION_NOT_FOUND` | Editar o borrar una valoración que no existe |
| `ValoracionError.NotFoundValoracionDeReserva` | 404 | `VALORACION_NOT_FOUND` | Consultar por reserva una reserva sin valoración |
| `ValoracionError.ErrorBorrado` | 422 | `VALORACION_DELETE_ERROR` | El repositorio no ha borrado ninguna fila |

Por qué cada tipo:

- **Conflicto (409)** cuando la petición es correcta pero choca con el estado actual de la reserva: no está finalizada o ya está valorada.
- **Prohibido (403)** cuando el recurso existe pero no es tuyo.
- **No encontrado (404)** distingue la reserva de la valoración. La consulta por reserva devuelve `VALORACION_NOT_FOUND`, porque lo que falta es la valoración, no la reserva.
- **Regla de negocio (422)** si el borrado no afecta a ninguna fila, por ejemplo si otra petición la borró justo antes.

Orden de las comprobaciones al crear: validación → la reserva existe → es del cliente → está finalizada → no está ya valorada. La propiedad se comprueba antes que el estado, para no revelar el estado de reservas ajenas.

## 4. RF-29 en el catálogo: dos bases de datos

Para completar RF-29 hubo que cambiar `VehiculoService`: los vehículos tienen que devolverse con sus valoraciones.

**El problema:** vehículos y valoraciones están en bases de datos distintas.

| Datos | Contexto | Conexión |
|---|---|---|
| Vehículos, fotos, concesionarios, pólizas | `PostgreDbContext` | Base de datos del catálogo |
| Usuarios, clientes, reservas, pagos, **valoraciones** | `AppDbContextUsuarios` | `DefaultConnection` |

Una FK entre dos bases de datos no es posible, y EF no puede hacer un `Include` entre contextos distintos.

**La solución:**

1. **Sin FK al vehículo.** `valoraciones.VehiculoId` es un `varchar(11)` con índice, igual que `Reserva.VehiculoId`. La integridad la garantiza la reserva, que ya apunta a un vehículo existente, y el servicio copia su `VehiculoId`.
2. **Composición en el servicio.** `VehiculoService` recibe `IValoracionesRepository`. Para cada vehículo obtenido del catálogo pide sus valoraciones con `GetByVehiculoId`, ordenadas de la más reciente a la más antigua, y las añade al DTO (`VehiculoDto.Valoraciones`).
3. **Consultas una detrás de otra.** `GetAll` y `GetPaged` recorren los vehículos con un `foreach` (`MapearConValoracionesAsync`). El repositorio de valoraciones comparte un único `DbContext` por petición, y EF Core no admite dos consultas simultáneas sobre el mismo contexto. La primera versión usaba `Task.WhenAll` y fallaba con más de un vehículo («A second operation was started on this context instance»).
4. **Caché.** `GetById` y `GetByMatricula` guardan el vehículo en caché, pero al leerlo de ella vuelven a consultar las valoraciones (`IncluirValoracionesAsync`). Así una valoración nueva, editada o borrada se ve al momento sin tener que invalidar la caché del catálogo.

## 5. Cambios y correcciones durante la integración

| Cambio | Motivo |
|---|---|
| Quitar `HasOne<VehiculoModel>()` de `AppDbContextUsuarios` y mapear `VehiculoId` como `varchar(11)` con índice | Esa relación metía `VehiculoModel` y `Foto` en el contexto de usuarios. `Foto` no tiene clave en ese contexto, el modelo de EF no se construía y fallaba todo el contexto, no solo las valoraciones. Además, el vehículo está en otra base de datos. |
| Migración `AddValoraciones` | La tabla `valoraciones` no existía en la base de datos. |
| Registrar `IValoracionesRepository` e `IValoracionService` en `DatabaseConfig` | La API no arrancaba: `VehiculoService` necesitaba el repositorio y no estaba registrado. |
| `ValoracionesController` usa el claim `cliente_id` | Usaba el id del usuario de Identity (`NameIdentifier`), que no es el `Cliente.Id` que guarda la reserva. Un cliente no habría podido valorar nunca su propia reserva. |
| `ValoracionesRepository.Update` guarda puntuación, texto y fecha | Solo cambiaba `UpdatedAt` y descartaba los datos nuevos. |
| `GetByReservaId` devuelve `VALORACION_NOT_FOUND` | Devolvía `RESERVA_NOT_FOUND` aunque la reserva existiera. |
| `CreateValoracionValidator` exige `ReservaId` | Un `Guid.Empty` pasaba la validación. |
| `CascadeMode.Stop` en `Texto` | Un texto vacío daba dos errores a la vez. |
| `VehiculoService.GetAll` y `GetPaged` consultan las valoraciones en secuencia | Las consultas en paralelo sobre el mismo `DbContext` fallaban (apartado 4). |

## 6. Tests

### 6.1 Unitarios (`Alquiler-Vehiculos.Tests/Unit`)

| Fichero | Tests | Qué comprueba |
|---|---|---|
| `Models/Valoraciones/ValoracionModelTests.cs` | 9 | Id nuevo y distinto por instancia, valores por defecto, `Fecha` en UTC, igualdad de record y copias con `with` |
| `Dto/Valoraciones/*DtoTests.cs` | 15 | Constructor, igualdad, `with` y deconstrucción de los tres DTOs |
| `Mappers/ValoracionMapperTests.cs` | 8 | `ToModel` usa el cliente y el vehículo recibidos, genera id y fechas de auditoría; `ToDto` solo expone `Id`, `Puntuacion`, `Texto` y `Fecha` |
| `Validators/Valoraciones/CreateValoracionValidatorTests.cs` | 21 | Rango de puntuación, texto vacío y límites de longitud (1, 2, 500, 501), reserva obligatoria, un solo error por texto vacío |
| `Validators/Valoraciones/UpdateValoracionValidatorTests.cs` | 20 | Las mismas reglas para la actualización |
| `Services/Valoraciones/ValoracionServiceTests.cs` | 33 | Todas las ramas del servicio con los repositorios simulados con Moq (ver abajo) |
| `Services/VehiculoServiceValoracionesTests.cs` | 15 | Valoraciones en `GetAll`, `GetPaged`, `GetById` y `GetByMatricula` |

Ramas de `ValoracionServiceTests`:

- **Create:** creación correcta; el vehículo se toma de la reserva; datos no válidos sin tocar los repositorios; reserva inexistente; reserva de otro cliente; reserva en cada uno de los seis estados no finalizados; prevalece el `403` sobre el `409`; reserva ya valorada sin crear nada.
- **Update:** actualización correcta, que solo cambia puntuación, texto y fecha sin modificar el original; datos no válidos; valoración inexistente; valoración de otro cliente; el repositorio devuelve `null`.
- **Delete:** borrado correcto; inexistente; de otro cliente sin borrar; el repositorio no borra nada (`422`).
- **GetByReservaId:** con valoración y sin ella (`VALORACION_NOT_FOUND`).

`VehiculoServiceValoracionesTests` comprueba que cada vehículo recibe solo sus valoraciones y en orden, que un vehículo sin valoraciones trae una lista vacía y no `null`, que no se consultan valoraciones si no hay vehículos o el vehículo no existe, que la caché guarda el detalle con sus valoraciones y las refresca al leerla, y que en `GetAll` y `GetPaged` **nunca hay dos consultas de valoraciones a la vez**. Este último test simula consultas lentas y mide cuántas llegan a estar en curso; con la versión de `Task.WhenAll` habría fallado.

### 6.2 Integración (`Integration/Repositories/Valoraciones/ValoracionesRepositoryTests.cs`)

20 tests contra PostgreSQL real (Testcontainers) aplicando las migraciones, que cubren todas las ramas del repositorio:

| Método | Ramas |
|---|---|
| `ExistsByReservaId` | Con valoración; reserva sin valoración; reserva inexistente |
| `Create` | Creación correcta; segunda valoración de la misma reserva (índice `UX_valoraciones_reserva`); reserva inexistente y cliente inexistente (FK) |
| `Update` | Actualiza puntuación, texto, fecha y `UpdatedAt`; conserva reserva, cliente, vehículo y `CreatedAt`; inexistente devuelve `null` sin cambiar nada |
| `Delete` | Borra solo la indicada; inexistente devuelve `false`; borrar dos veces |
| `GetById`, `GetByReservaId` | Encontrada (sin seguimiento de EF) y no encontrada |
| `GetByVehiculoId` | Solo las del vehículo y de la más reciente a la más antigua; vehículo sin valoraciones; tabla vacía |

### 6.3 Bruno E2E

**Carpeta `16 - VALORACIONES`** (`[360]`–`[390]`). Es autosuficiente: prepara su propia reserva y no depende de lo que deje la carpeta 15. Solo usa los tokens de `1 - AUTHENTICATION`.

| Bloque | Peticiones | Qué comprueba |
|---|---|---|
| Preparación | `[360]`–`[365]` | Busca una categoría libre en otra semana distinta a la de la carpeta 15, reserva, paga, recoge y devuelve, y deja la reserva Finalizada. En medio, `[363]` comprueba que una reserva confirmada aún no se puede valorar (`409 RESERVA_NO_FINALIZADA`) |
| Crear | `[366]`–`[374]` | Sin token `401`; mecánico `403`; trabajador sin perfil de cliente `403`; datos no válidos `400`; reserva vacía `400`; reserva inexistente `404`; reserva de otro cliente `403`; creación correcta `201`; duplicada `409` |
| Consultar | `[375]`–`[380]` | Por reserva `200` y sin valoración `404`; el vehículo la incluye por id, por matrícula, en el listado (solo ese vehículo) y en el paginado |
| Actualizar | `[381]`–`[385]` | Datos no válidos `400`; inexistente `404`; de otro cliente `403`; correcta `200`; el vehículo muestra los datos nuevos aunque su detalle estuviera en caché |
| Eliminar | `[386]`–`[390]` | De otro cliente `403`; correcta `204`; el vehículo deja de mostrarla; repetir el borrado `404`; la consulta por reserva vuelve a dar `404` |

El «otro cliente» es el que se da de alta en `[002]` de `1 - AUTHENTICATION` (`nuevoClienteToken`).

**Cambios en `5 - VEHICULOS`.** Esta carpeta se ejecuta antes de que exista ninguna valoración, así que solo comprueba que el campo `valoraciones` viene en la respuesta como lista. Se añadió esa comprobación a:

- `[022] Listar como Admin`: cada vehículo del listado.
- `[023] Paginar como Admin`: cada vehículo de la página.
- `[057] Consultar vehículo disponible sin token`: detalle por id.
- `[058] Consultar por matrícula sin token`: detalle por matrícula.

Que las valoraciones aparezcan con contenido real lo comprueba la carpeta 16 (`[377]`–`[380]`, `[385]` y `[388]`).

Ejecución aislada en Docker:

```powershell
./scripts/bruno-e2e.ps1 -Carpetas "1 - AUTHENTICATION","16 - VALORACIONES"
./scripts/bruno-e2e.ps1 -Carpetas "1 - AUTHENTICATION","5 - VEHICULOS","16 - VALORACIONES"
```

Resultado: `1 - AUTHENTICATION` + `16 - VALORACIONES` pasan completas (42 peticiones, 72 comprobaciones). En `5 - VEHICULOS` pasan las cuatro comprobaciones nuevas. Esa carpeta se detiene después en `[077] Crear con foto de extensión no permitida`, que espera `422 EXTENSION_NO_PERMITIDA` y recibe `400 VALIDACION`. Es un fallo anterior y ajeno a las valoraciones.
