# Taller: persistencia en base de datos y transacciones (RF-05, RF-08)

Este documento explica cómo se ha refactorizado el módulo de partes de taller para que abrir
o cerrar un parte y cambiar el estado del vehículo ocurran **juntos o no ocurran**.

> **RF-05 (fragmento):** entrada en taller → `Mantenimiento`; reparación terminada → `Disponible`.
> **RF-08:** cada entrada al taller abre un parte; un vehículo solo puede tener un parte abierto.

## 1. Situación de partida

| Aspecto | Antes |
|---|---|
| Dónde se guardaban los partes | En memoria (`InMemoryParteTallerRepository`, un `Dictionary` singleton) |
| «Un solo parte abierto por vehículo» | Un `lock` en memoria |
| Estado del vehículo | No cambiaba al abrir ni cerrar un parte (RF-05 sin cumplir) |
| Relación parte → vehículo | Sin clave foránea; el modelo lo dejaba pendiente |

Una primera versión cambiaba el estado desde `ParteTallerService` con `vehiculoRepository.Update`,
y tenía estos problemas:

1. **Guardaba el parte antes de comprobar el vehículo.** Si el cambio de estado fallaba (por
   ejemplo, un vehículo `Retirado`), el parte quedaba abierto, la API devolvía error y, por
   RF-08, el vehículo quedaba bloqueado para siempre.
2. **Usaba `Update`, pensado para el `PUT` del vehículo**, que según su propio contrato no
   cambia el estado. Funcionaba solo porque la entidad seguía rastreada por EF.
3. **Permitía meter en el taller un vehículo `Reservado` o `EnAlquiler`**, dejando reservas
   vivas sobre un coche que no se puede entregar (RF-07).
4. **Partes en memoria y estado en base de datos:** tras un reinicio, los partes desaparecían
   y el vehículo se quedaba en `Mantenimiento` sin ningún parte que cerrar.

## 2. Decisiones

### 2.1. Los partes pasan a la base de datos del catálogo

`ParteTaller` se guarda ahora con EF Core en **`PostgreDbContext`** (base `catalogo`), la misma
base que los vehículos.

**Por qué ese contexto:** una transacción solo puede abarcar una base de datos. Los vehículos
están en `catalogo`; las reservas y los usuarios, en `alquiler` (`AppDbContextUsuarios`).
Para que el parte y el estado del vehículo se guarden en la misma transacción, los partes
tienen que vivir junto a los vehículos.

Esquema (migración `20261206162454_AddPartesTaller`):

| Elemento | Detalle | Motivo |
|---|---|---|
| Tabla `partes_taller` | `Id`, `Fecha`, `QuienLoTramita`, `Descripcion` (1000), `VehiculoId` (11), `Estado` | |
| FK `VehiculoId → Vehiculos.Id` | `ON DELETE RESTRICT` | Integridad real, posible al compartir base. Conserva el historial: las bajas de vehículos son lógicas. |
| `UX_partes_taller_vehiculo_abierto` | Único sobre `VehiculoId`, **parcial** `WHERE "Estado" = 0` | RF-08 garantizado por la base de datos, aunque lleguen dos peticiones a la vez. Solo cuenta los abiertos: el historial puede tener muchos cerrados. |
| `IX_partes_taller_VehiculoId`, `IX_partes_taller_Estado` | Índices normales | Historial por vehículo y listado de abiertos (CU-08). |
| `QuienLoTramita` | Sin FK | El trabajador vive en la otra base de datos. |

La API aplica la migración al arrancar, como el resto del catálogo.

### 2.2. Repositorio con EF Core

`ParteTallerRepository` sustituye a la versión en memoria en la inyección de dependencias
(`Scoped`, porque comparte el contexto de la petición). La interfaz `IParteTallerRepository`
no cambia.

- `AgregarAsync` no consulta antes: inserta y, si el índice único parcial lo rechaza, devuelve
  `false` y suelta la entidad del contexto para que no se reintente en el siguiente guardado.
- `ActualizarAsync` carga la fila rastreada y le copia los valores, en lugar de adjuntar la
  instancia recibida, para no chocar con otra rastreada con la misma clave en la petición.
- Las consultas usan `AsNoTracking` y ordenan por fecha de entrada.

`InMemoryParteTallerRepository` se mantiene solo como doble en los tests unitarios.

### 2.3. Servicio transaccional `TallerTransactionsService`

Siguiendo el patrón de `VehiculoTransactionsService`, los casos de uso que tocan dos tablas se
llevan a un servicio propio en `Services/Taller/Transactions/`, que delega el límite
transaccional en **`ITransactionManager` → `EfTransactionManager`**.

| Dependencia | Base de datos | ¿Dentro de la transacción? |
|---|---|---|
| `IParteTallerRepository` | `catalogo` | Sí |
| `IVehiculoRepository` | `catalogo` | Sí |
| `ITransactionManager` (`EfTransactionManager`) | `catalogo` | La abre |
| `IReservaRepository` | `alquiler` | No: solo se consulta |

`EfTransactionManager` revierte si el `Result` es un fallo o si se lanza una excepción, y
confirma si es un éxito. Por eso cada regla de negocio devuelve un `Result` fallido en lugar
de lanzar.

### 2.4. Cambio de estado con *compare-and-set*

Se añade `IVehiculoRepository.CambiarEstado(id, esperado, nuevo)`:

```sql
UPDATE "Vehiculos" SET "Estado" = @nuevo, "UpdatedAt" = now()
WHERE "Id" = @id AND "Activo" AND "Estado" = @esperado
```

El estado esperado viaja en el `WHERE`. Si otro proceso lo cambió entre la lectura y la
escritura, no se pisa su cambio y el método devuelve `false`. Es el mismo patrón que ya
usaban `SoftDelete` y `Restore`, y participa en la transacción en curso.

### 2.5. `ParteTallerService` delega y notifica después del commit

`ParteTallerService` conserva lo que no es transaccional: comprobar que el tramitador es un
mecánico activo (RF-12), validar los datos y enviar la notificación de SignalR. La
notificación se envía **solo después del commit**, para no avisar nunca de un cambio que se ha
revertido. Ya no usa `vehiculoRepository.Update`.

## 3. Flujos

### Abrir un parte

```
ParteTallerService.AbrirParteAsync
  1. Tramitador mecánico y activo ................................ 403 / 422
  2. Validación de datos (id de 11 caracteres, descripción) ...... 400
  3. TallerTransactionsService.AbrirParteAsync ── BEGIN
       a. El vehículo existe .................................... 404
       b. Está activo y Disponible .............................. 409 (ParteAbiertaExistente si ya
                                                                  está en taller con parte abierto)
       c. Sin reservas vivas .................................... 409
       d. CambiarEstado(Disponible → Mantenimiento) ............. 409 con el estado real si falla
       e. AgregarAsync(parte); el índice decide ................. 409 ParteAbiertaExistente
       f. Sin reservas vivas, otra vez .......................... 409
     ── COMMIT (o ROLLBACK si cualquier paso falla)
  4. Notificación «entrada en taller»
```

Los pasos a–c solo leen y sirven para responder con el motivo exacto. La garantía la dan d y
e. Si e o f fallan, el `ROLLBACK` deshace también el paso a `Mantenimiento` ya escrito en d.

### Cerrar un parte

```
ParteTallerService.CerrarParteAsync
  1. Tramitador mecánico y activo ................................ 403 / 422
  2. TallerTransactionsService.CerrarParteAsync ── BEGIN
       a. El parte existe ....................................... 404
       b. Está abierto .......................................... 409 YaCerrada
       c. CambiarEstado(Mantenimiento → Disponible)
       d. Parte → Cerrado
     ── COMMIT
  3. Notificación «salida del taller»
```

Si en c el vehículo no estaba en `Mantenimiento` (datos incoherentes de antes de esta
refactorización), el parte se cierra igualmente, el estado del vehículo no se toca y queda un
aviso en el log. Si se rechazara, el parte no se podría cerrar nunca y bloquearía la baja del
vehículo (RF-01).

### Errores nuevos (`ParteTallerError`)

| Código | HTTP | Cuándo |
|---|---|---|
| `VEHICULO_NO_DISPONIBLE_PARA_TALLER` | 409 | El vehículo está reservado, alquilado, retirado o en mantenimiento sin parte. |
| `VEHICULO_CON_RESERVAS_VIVAS` | 409 | Tiene reservas `Pendiente`, `Confirmada` o `EnCurso`. |

## 4. Límites conocidos

### 4.1. Reservas en otra base de datos

Las reservas están en la base `alquiler` y no pueden entrar en la transacción: PostgreSQL no
permite una transacción entre dos bases, y una transacción distribuida necesitaría un
coordinador (MSDTC) que no existe en los contenedores Linux.

El servicio comprueba las reservas antes de escribir y otra vez antes del commit, pero queda
una ventana: si un cliente reserva el mismo coche **en el mismo instante** en que entra al
taller, el módulo de reservas puede sobrescribir `Mantenimiento` con `Reservado`.
`CatalogoProviderService.ActualizarEstadoVehiculoAsync` escribe el estado sin comprobar el
actual, a partir de un valor leído antes de crear la reserva.

**Solución propuesta (no implementada):** que el módulo de reservas también actualice el estado
con *compare-and-set*, sin salir nunca de `Mantenimiento` ni de `Retirado`, y anule la reserva
recién creada (409) si el vehículo ha dejado de estar disponible. Es el patrón de compensación
(*saga*) habitual cuando los datos están repartidos entre varias bases.

### 4.2. Sin endpoints del taller

No existe ningún controlador que use `IParteTallerService`, así que hoy no se puede abrir ni
cerrar un parte por la API. Solo lo usan `VehiculoService` (para comprobar partes abiertos
antes de una baja) y `VehiculoTransactionsService`.

### 4.3. Fuera de alcance

RF-05 «avería o incidencia durante la devolución → `Mantenimiento`» pertenece a la devolución
de la reserva y sigue sin implementar.

## 5. Ficheros

| Fichero | Cambio |
|---|---|
| `Data/Context/PostgreDbContext.cs` | `DbSet<ParteTaller>`, configuración, FK e índices |
| `Migrations/Catalogo/20261206162454_AddPartesTaller.cs` | Tabla e índices |
| `Repositories/Taller/ParteTallerRepository.cs` | Nuevo: repositorio con EF Core |
| `Repositories/Taller/InMemoryParteTallerRepository.cs` | Queda como doble de pruebas |
| `Repositories/Vehiculo/MainModel/IVehiculoRepository.cs`, `VehiculoRepository.cs` | Nuevo `CambiarEstado` |
| `Services/Taller/Transactions/ITallerTransactionsService.cs`, `TallerTransactionsService.cs` | Nuevo servicio transaccional |
| `Services/Taller/ParteTallerService.cs` | Delega en el servicio transaccional; notifica tras el commit |
| `Errors/Taller/ParteTallerError.cs` | Dos errores nuevos |
| `Infrastructure/TallerConfig.cs` | Registro `Scoped` del repositorio y del servicio transaccional |

## 6. Pruebas

| Clase | Tipo | Tests | Qué demuestra |
|---|---|---|---|
| `ParteTallerRepositoryTests` | Integración (PostgreSQL) | 12 | Persistencia; índice parcial con dos peticiones **simultáneas**; FK; no se borra un vehículo con partes; consultas ordenadas; cerrar un parte leído en la misma petición. |
| `TallerTransactionsIntegrationTests` | Integración (PostgreSQL + `EfTransactionManager`) | 5 | **Atomicidad:** si el parte no se guarda, el vehículo vuelve a `Disponible`; si aparece una reserva antes del commit, no queda nada; ciclo abrir, cerrar y volver a abrir. |
| `TallerTransactionsServiceTests` | Unitaria | 14 | Cada regla del flujo y que en los rechazos no se escribe nada. |
| `ParteTallerServiceTests` | Unitaria | 20 | Permisos de mecánico, validación, consultas y flujo completo con el servicio transaccional real. |
| `CatalogoMigrationTests` | Integración | 2 | La migración crea la tabla y el índice parcial, y se revierte. |
| `TallerConfigTests` | Unitaria | 1 | Registros y ciclo de vida en la inyección de dependencias. |
