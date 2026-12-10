# Informe: tests de Bruno de almacenamiento de fotos (RF-48)

Rama `fix/storage`. Carpetas ejecutadas: `4 - VEHICULOS`, `5 - MARCAS`, `6 - CONCESIONARIOS`,
`7 - HISTORICO CATALOGO`, `9 - FOTOS` y `10 - VALIDACIONES VEHICULOS`, en el entorno aislado
de `compose.e2e.yaml` y sin `--bail`, para ver todos los fallos y no solo el primero.

## Resultado

| | Peticiones | Fallidas | Aserciones fallidas |
|---|---|---|---|
| Antes de actualizar | 236 | **33** | 34 |
| Después de actualizar los tests | 236 | **5** | 5 |
| Después de corregir el fallo A (fotos retiradas) | 236 | **4** | 4 |
| Después de corregir B y C (errores del fichero) | 236 | **2** | 2 |
| Después de resolver D (F12 acepta 404) | 236 | **1** | 1 (F04, intermitente) |
| Después de resolver E (F04 con margen) | 236 | **0** | 0 |

| Carpeta | Casos | Fallos |
|---|---|---|
| 4 - VEHICULOS | 107 | 0 |
| 5 - MARCAS | 15 | 0 |
| 6 - CONCESIONARIOS | 15 | 0 |
| 7 - HISTORICO CATALOGO | 22 | 0 |
| 9 - FOTOS | 39 | 0 (ejecutada 3 veces seguidas, sin fallos) |
| 10 - VALIDACIONES VEHICULOS | 74 | 0 |

Los fallos que quedan **no son tests desactualizados**: detectan comportamientos de la API que
no cumplen el contrato de errores. No se han tocado para que sigan avisando.

> Para ejecutar, esta rama necesitaba compilar: en `AppDbContextUsuarios.cs` faltaba el `});`
> que cierra el bloque de `Extra`, un error que venía del merge de `dev`. Se ha añadido.

## Tests actualizados (desactualizados respecto a la API)

### 1. `foto` pasó a llamarse `fotoRuta` (la mayoría de los fallos, en cascada)

El commit `f34e724` renombró `VehiculoDto.Foto` (el nombre de la foto) a `FotoRuta` (la ruta,
`/uploads/vehiculos/<nombre>`). Los tests leían `vehiculo.foto`, obtenían `undefined` y no
guardaban el id del vehículo ni el nombre de la foto, así que fallaban en cadena con 404.

**Cambio:** se lee `fotoRuta`, se comprueba que es una ruta de `/vehiculos/` y se guarda el
**nombre** (último tramo de la ruta), porque se usa en URLs como `/api/fotos/{nombre}`.

Ficheros: `[123]`, `[125]`, `[131]`, `[134]`, `[152]`, `V03`, `V16b`, `F01` y `F14`.
F14 fallaba por lo mismo: al guardar la variable, `foto: undefined` desaparecía y la comparación
de la flota no coincidía.

### 2. Ficheros no válidos: 422 → 400 `VALIDACION` (4 peticiones)

La refactorización del almacenamiento (`c44e1ac` y `62a66b3`) llevó las comprobaciones de tamaño,
extensión y MIME a `FileValidator`. Ahora devuelven **400 `VALIDACION`**, y los mensajes van
en `details`. Antes eran **422** con códigos propios (`ARCHIVO_MUY_GRANDE`,
`EXTENSION_NO_PERMITIDA`, `TIPO_CONTENIDO_NO_PERMITIDO`). Es coherente con el enunciado, que
pide 400 para datos no válidos.

**Cambio:** se exige `400`, el código `VALIDACION` y el **mensaje concreto** de `FileValidator`
en `details`, para que cada test siga aislando su causa y no acepte cualquier 400.

| Test | Mensaje exigido |
|---|---|
| `F08` 5 MiB + 1 byte | «El archivo es demasiado grande.» |
| `F09` extensión `.exe` | «La extensión del archivo no está permitida.» |
| `F10` MIME `text/plain` | «El tipo de contenido no está permitido.» |
| `[077]` alta de vehículo con `.txt` (renombrado a `(400)`) | «La extensión del archivo no está permitida.» |

Los códigos de `StorageError` (`ArchivoMuyGrande`, `ExtensionNoPermitida`, etc.) quedan sin uso.

### 3. Baja de la foto de un vehículo retirado: ahora 409 (5 peticiones)

El commit `6891087` (posterior a estos tests) añadió una regla con su propio error y su propio
test unitario: **no se puede dar de baja una foto que use un vehículo, aunque esté retirado**
(`409 FOTO_REFERENCIADA`). Conserva la foto del histórico, en línea con RF-48. Los tests de Bruno
esperaban poder darla de baja.

| Test | Antes | Ahora |
|---|---|---|
| `[136]` | Dar de baja la foto del vehículo retirado → 200 | **Rechazada con 409 `FOTO_REFERENCIADA`** |
| `[137]` | El público no descarga la foto retirada en `[136]` | El público no descarga la foto **sustituida**, que sí está dada de baja |
| `[138]` | Metadatos de la foto retirada (`activo: false`) | La foto sigue **activa y sin modificar** tras el rechazo |
| `[139]` | Renombrado: el personal descarga el archivo histórico | Sin cambios en la comprobación |
| `V18` | Limpieza: dar de baja la foto → 200 | La foto del vehículo retirado se conserva → 409 |

### 4. `F04`: diagnóstico más claro

Compara los metadatos de la subida (POST) con los de la consulta (GET). Ahora compara campo a
campo, con la misma exigencia, para que el fallo diga qué campo difiere.

## Fallos que quedan: problemas de la API

### A. El público ve y descarga fotos dadas de baja · `[126]`, `[137]` · ✅ **corregido**

> **Corrección aplicada:** `FotoService.GetById` (consulta pública) vuelve a responder 404 para
> fotos inactivas o con fecha de baja. `GetHistoricoById` (personal) hace la búsqueda sin
> filtro, y `SoftDelete`/`HardDelete` la usan para no cambiar su comportamiento. Se han
> actualizado los dos tests que afirmaban el comportamiento erróneo, ambos del commit `6891087`:
> `FotoServiceTests.GetById_FotoRetirada_*` y
> `FotosArchivoControllerTests.GetArchivo_FotoDadaDeBaja_*`. Pasan `[126]` y `[137]`, y siguen
> pasando las consultas del personal (`[127]`, `[128]` y `[139]`).

Descripción original del fallo:

`GET /api/fotos/{nombre}` y `GET /api/fotos/{nombre}/archivo` son públicos y devuelven **200**
para una foto dada de baja (la foto sustituida de un vehículo). Deberían devolver 404.

**Causa:** el commit `c44e1ac` quitó de `FotoService.GetById` esta comprobación:

```csharp
if (!foto.Activo || foto.DeletedAt is not null) return FotoError.FotoNotFound(nombre);
```

Ahora `GetById` (público) y `GetHistoricoById` (personal) hacen lo mismo, y
`FotoRepository.GetById` no filtra por `Activo`.

**Arreglo propuesto:** recuperar esa comprobación en `GetById` y dejar `GetHistoricoById` sin
filtro para el personal.

> **B y C corregidos juntos.** `FotoService.PrepareAsync` acepta ahora `IFormFile?`. Un fichero
> ausente devuelve un `ValidationError` («Debe proporcionar una imagen con contenido.»), y los
> errores de `FileValidator` se agrupan bajo la clave `archivo`. El controlador ya no comprueba
> el `null`: delega en el servicio, que es quien valida. Hacía falta tratar el `null` aparte
> porque FluentValidation no admite validar una instancia nula. Pasan F06 y F07, y F08–F10 y
> `[077]` siguen pasando. Nuevos tests unitarios en `FotoServiceTests`.

### B. Subir sin archivo no devuelve detalle · `F06` · ✅ **corregido**

`POST /api/fotos` sin el campo `archivo` responde **400 sin cuerpo**, porque
`FotosController.Create` hace `if (archivo is null) return BadRequest();`. El test espera el
formato común de error con `details.archivo`.

**Arreglo propuesto:** devolver un `ValidationError` con el campo `archivo`
(«Debe proporcionar una imagen con contenido.»).

### C. Archivo vacío: el error no indica el campo · `F07` · ✅ **corregido**

Responde **400 `VALIDACION`**, pero `details` no tiene la clave `archivo`. `FileValidator`
valida el `IFormFile` entero (`RuleFor(file => file)`), así que FluentValidation no asocia el
error a ningún campo con nombre.

**Arreglo propuesto:** en `FotoService.PrepareAsync`, agrupar los errores del fichero bajo la
clave `archivo`. Así, B y C devolverían el mismo formato.

> **Decisión:** se acepta el 404 y **no** se recupera la validación del nombre. Un nombre con `..`
> se trata como cualquier foto inexistente. F12 se ha actualizado para esperar
> `404 FOTO_NO_ENCONTRADA`, y sigue comprobando que no hay error de servidor.

### D. Nombre de foto con `..` → 404 en vez de 400 · `F12` · ✅ **resuelto (test actualizado)**

`GET /api/fotos/invalida..jpg` responde **404** («no encontrada») en lugar de un 400 de
validación. El commit `c44e1ac` quitó la comprobación «el identificador debe ser un nombre de
foto, no una ruta».

**Gravedad baja:** no hay riesgo de recorrer rutas. El nombre solo se usa para buscar en la
base de datos, y el fichero se sirve con el nombre guardado, no con el recibido. Hay que decidir
si se recupera la validación o si se cambia el test para aceptar el 404.

> **Decisión:** no se cambia la API. El test compara las fechas **con un margen de 1 ms**
> (`closeTo` de Chai, sobre `new Date(...).getTime()`) en lugar de con igualdad exacta: las dos
> fechas representan el mismo instante, solo cambia la precisión con que se escriben. El resto
> de campos se siguen comparando de forma exacta. En los tests de .NET, el equivalente es
> `BeCloseTo` de FluentAssertions.

### E. `createdAt` con distinta precisión · `F04` · ✅ **resuelto (comparación con margen)**

Ha fallado en dos de las tres ejecuciones:

```
campo createdAt: expected '2026-12-06T19:02:25.300374Z' to deeply equal '2026-12-06T19:02:25.3003745Z'
```

El POST devuelve la fecha generada en .NET (7 decimales) y el GET la leída de PostgreSQL, que
guarda microsegundos (6 decimales). Solo coinciden cuando el séptimo decimal es 0, así que el
test pasa o falla según el instante de la subida.

**Arreglo propuesto:** redondear `CreatedAt` a microsegundos al crear la foto, para que el POST
devuelva lo mismo que se guarda.

## Resumen

| Fallo | Test | Causa | Tipo |
|---|---|---|---|
| A | `[126]`, `[137]` | El público accedía a fotos dadas de baja | ✅ Corregido |
| B | `F06` | 400 sin cuerpo al subir sin archivo | ✅ Corregido |
| C | `F07` | El error de archivo vacío no indicaba el campo | ✅ Corregido |
| D | `F12` | Se quitó la validación del nombre | ✅ Se acepta el 404; test actualizado |
| E | `F04` | Precisión de `createdAt` (intermitente) | ✅ El test compara fechas con margen de 1 ms |

## Cómo reproducirlo

Desde la raíz del repositorio, con Docker Desktop arrancado:

```powershell
.\scripts\bruno-e2e.ps1 -Carpetas "4 - VEHICULOS","5 - MARCAS","6 - CONCESIONARIOS","7 - HISTORICO CATALOGO","9 - FOTOS","10 - VALIDACIONES VEHICULOS"
```

El script usa `--bail` y se para en el primer fallo. Para ver todos, hay que quitar esa opción
de una copia del script.
