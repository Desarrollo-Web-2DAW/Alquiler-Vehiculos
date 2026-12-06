# RF-06: consulta de la flota

> **RF-06:** la flota se consulta de dos formas distintas. Pidiendo una unidad concreta por su
> identificador de 11 caracteres o por su matrícula se devuelve ese vehículo, con todos sus datos.
> Pidiendo unidades por marca, modelo, categoría, estado, tipo de combustible o características
> ("quiero un Renault Megane", "quiero un turismo de gasolina para el 12 al 15") se devuelve un
> recuento por agrupación: cuántas unidades hay en total y cuántas están libres para el momento
> o el rango pedido, que es lo que más le interesa al administrador. Un modelo o una categoría
> cuyas unidades están todas ocupadas no aparece en la respuesta del cliente; el administrador sí
> ve el recuento completo, aunque esté a cero.

## Cómo se cumple

| Parte del requisito | Implementación |
|---|---|
| Unidad concreta por identificador de 11 caracteres | `GET /api/vehiculo/{id}`. El id lo genera el servidor (`YouTubeIdValueGenerator`). |
| Unidad concreta por matrícula | `GET /api/vehiculo/matricula/{matricula}` |
| "Con todos sus datos" | Ambas devuelven `VehiculoDto` completo. |
| Búsqueda por marca, modelo, categoría, estado, combustible o características | `GET /api/vehiculo/search` con `QueryRequestVehiculoDto`: `marca`, `modelo`, `categoria`, `estado`, `combustible`, `transmision`, `plazasMinimas`, `maleteroLitrosMinimos` y `autonomiaKmMinima`. |
| "Para el 12 al 15" | Mismo endpoint con `fechaRecogida` y `fechaDevolucion`. |
| Recuento por agrupación | `QueryResponseVehiculoDto`: `marca`, `modelo`, `categoria`, `unidadesTotales` y `unidadesLibres`. |
| Libres "para el momento" | Sin fechas: unidad activa y en estado `Disponible`. |
| Libres "para el rango pedido" | Con fechas: unidad activa, ni en `Mantenimiento` ni `Retirado`, y sin reservas vivas que se solapen con el rango. |
| El cliente no ve grupos con todas sus unidades ocupadas | Fuera del perfil Admin se eliminan los grupos con `unidadesLibres = 0`. |
| El administrador ve el recuento completo aunque esté a cero | El perfil Admin conserva esos grupos. |

Código principal:

- `Controllers/Vehiculo/VehiculoController.cs`: `GetById`, `GetByMatricula` y `GetByFilters`.
- `Services/Vehiculo/VehiculoService.cs`: `GetByFilters` y `EstaLibre`.
- `Repositories/Vehiculo/MainModel/VehiculoRepository.cs`: `GetByFilters` (filtros en base de datos).
- `Repositories/Reservas/IReservaRepository.cs`: `FindVehiculosOcupadosAsync` (ocupación por rango).
- `Validators/Catalogo Vehiculos/Query/QueryRequestVehiculoValidator.cs`: validación de la consulta.

## Decisiones y por qué

### 1. Qué ve cada perfil en la ficha de una unidad

Las dos consultas individuales son públicas (`AllowAnonymous`), porque RF-46 permite al público
consultar el catálogo. El cliente y el público solo reciben la ficha si la unidad está activa
y `Disponible`; si no, la respuesta es **404**, como si no existiera. El personal (Trabajador,
Responsable y Admin) ve cualquier unidad, también las retiradas.

**Por qué:** RF-46 dice que el cliente "solo puede consultar el catálogo con las unidades
disponibles". Responder 404 en lugar de 403 evita revelar que esa unidad existe. El personal
necesita ver las unidades reservadas, alquiladas o retiradas para gestionarlas.

### 2. La agrupación es marca + modelo + categoría

Cada grupo corresponde a un modelo concreto de una marca dentro de su categoría de negocio.

**Por qué:** es la agrupación que responde a los dos ejemplos del enunciado. En "quiero un
Renault Megane" el grupo es el propio modelo. En "quiero un turismo de gasolina" el resultado
son los modelos de esa categoría, cada uno con su recuento. Si todas las unidades de una
categoría están ocupadas, desaparecen todos sus grupos y la categoría no aparece en la
respuesta del cliente, que es lo que pide RF-06. Agrupar por modelo da además al administrador
más detalle que un único recuento por categoría.

### 3. Las unidades retiradas no cuentan en el total

Antes de agrupar se descartan las unidades inactivas (dadas de baja). Un modelo con todas sus
unidades retiradas no aparece, ni siquiera para el administrador.

**Por qué:** RF-06 pide "cuántas unidades hay en total". Una unidad retirada ya no forma parte
de la flota: no se puede reservar (RF-05) y no está "ocupada", está fuera de servicio.
Contarla inflaría el total con vehículos que la empresa ya no tiene disponibles, y un modelo
solo con unidades retiradas aparecería como un grupo vacío (0 de 0) sin información útil. El
requisito de "verlo a cero" se refiere a las **unidades libres**: un modelo con todas sus
unidades reservadas, alquiladas o en taller sí aparece para el administrador con `N/0`.

Consecuencia: el filtro `estado=Retirado` es válido pero siempre devuelve una lista vacía.
Para consultar unidades retiradas, el personal usa la consulta individual o el listado.

### 4. "Libre" depende de si se pregunta por el momento o por un rango

| Consulta | Una unidad cuenta como libre si… |
|---|---|
| Sin fechas (el momento) | está activa y su estado actual es `Disponible`. |
| Con `fechaRecogida` y `fechaDevolucion` (el rango) | está activa, no está en `Mantenimiento` ni `Retirado` y no tiene reservas vivas (`Pendiente`, `Confirmada` o `EnCurso`) que se solapen con el rango. |

**Por qué:** el estado del vehículo describe el presente. Una unidad que hoy está `Reservado`
o `EnAlquiler` puede estar libre del 12 al 15, y una que hoy está `Disponible` puede tener una
reserva justo esos días. Con fechas, lo que decide es la ocupación en ese rango, y la fuente
de esa información es el módulo de reservas.

`Mantenimiento` excluye siempre porque no hay una fecha prevista de salida del taller: no se
puede prometer una unidad que quizá siga en reparación. Es la misma regla que aplica el módulo
de reservas al aceptar una reserva.

### 5. La misma fuente de ocupación que el módulo de reservas

La consulta usa `IReservaRepository.FindVehiculosOcupadosAsync`, la misma que
`ReservaService.GetDisponibilidadAsync` y que el alta de reservas. Una reserva ocupa el rango
pedido si `recogida < devolucionPedida` y `devolucion > recogidaPedida`.

**Por qué:** así la búsqueda del catálogo y la disponibilidad de reservas dan siempre el mismo
número para el mismo rango. Si la búsqueda dice que hay una unidad libre, la reserva de esa
unidad no se rechazará por solape.

Las unidades ocupadas se descartan solo del recuento de libres, nunca antes de agrupar: siguen
formando parte del total.

### 6. El perfil se obtiene del token, nunca de la petición

El controlador decide la vista con `User.IsInRole("Admin")` y se la pasa al servicio. No
existe ningún parámetro de consulta que permita pedir la vista de administrador.

**Por qué:** si el perfil llegara en la petición, cualquier cliente podría ver los grupos a
cero. Solo el **Admin** ve la vista completa. Trabajador, Responsable y Mecánico reciben la
vista pública, porque RF-06 reserva el recuento completo al administrador.

### 7. Validación de la consulta (400)

- `categoria`, `estado`, `combustible` y `transmision` deben ser un valor de su enum
  (sin distinguir mayúsculas). No se admiten números ni listas separadas por comas.
- `plazasMinimas` y `autonomiaKmMinima` deben ser mayores que 0, y `maleteroLitrosMinimos` no
  puede ser negativo.
- Las fechas van en pareja: si llega solo una, la respuesta es 400.
- La recogida no puede estar en el pasado.
- El rango debe durar entre 1 y 30 días, contados de fecha a fecha.

**Por qué:** RF-03 exige rechazar con 400 los valores fuera de las listas cerradas. Ignorar en
silencio un filtro no válido devolvería un recuento de otra búsqueda distinta, sin que el
usuario lo supiera.

### 8. No se comprueba el horario de oficina en la búsqueda

La búsqueda por rango no valida que la recogida y la devolución caigan en horario de oficina.
Sí se valida al crear la reserva (RF-11).

**Por qué:** RF-06 trata de consultar disponibilidad, no de reservar. La comprobación del
horario está en un método privado de `ReservaService`; exigirla en la búsqueda obligaría a
duplicarla o a extraerla a un servicio compartido. Queda como posible mejora.

## Pruebas

### Unitarias: `Unit/Services/VehiculoServiceQueryTests.cs`

| Test | Qué demuestra |
|---|---|
| `GetByFilters_SegunPerfil_ConservaTotalesYOcultaSoloGruposSinLibres` | El Admin ve el grupo a cero y el resto no. Las unidades inactivas no cuentan. |
| `GetByFilters_SinIndicarPerfil_AplicaVistaPublica` | Por defecto se aplica la vista pública. |
| `GetByFilters_MarcasModelosYCategoriasDistintos_NoMezclaGrupos` | La clave de agrupación es marca + modelo + categoría. |
| `GetByFilters_ConFechas_CuentaLibresSegunReservasDeLaFranjaYNoSegunEstadoActual` | Con fechas, las unidades hoy Reservado o EnAlquiler cuentan como libres si no están ocupadas en el rango. |
| `GetByFilters_ConFechasYTodoOcupado_SoloElAdminVeElGrupo` | Recuento a cero visible solo para el Admin en una búsqueda por rango. |
| `GetByFilters_ModeloConTodasSusUnidadesRetiradas_NoApareceNiParaElAdmin` | Decisión 3. |
| `GetByFilters_SinFechas_NoConsultaReservas` | Sin fechas se usa el estado actual y no se consulta el módulo de reservas. |
| `GetByFilters_FechasInvalidas_Devuelve400SinConsultarReservas` | Un rango no válido no llega a consultar nada. |
| `GetByFilters_EntradaInvalida_Devuelve400SinConsultar` | Valores fuera de las listas cerradas dan 400. |

### De extremo a extremo con Bruno: `11 - BUSQUEDAS`

La carpeta crea su propia flota con una marca única, para que los recuentos sean exactos y no
dependan de la semilla:

| Modelo | Categoría | Unidades |
|---|---|---|
| Alfa | Hatchback | V1, V2 (se retira) y V3 |
| Beta | Suv | V4 y V5 |
| Gamma | Furgoneta | V6 (se retira) |

| Peticiones | Qué demuestran |
|---|---|
| `[211]`–`[241]` | Cada filtro y su combinación, con el recuento exacto por perfil. |
| `[221]`, `[222]`, `[225]`, `[235]` | Decisión 3: un grupo solo con unidades retiradas no aparece. |
| `[243]`–`[251]` | Filtros con valores no válidos dan 400 (decisión 7). |
| `[255]`–`[264]` | Consultas individuales por id y por matrícula según el perfil (decisión 1). |
| `[268]`, `[271]` | El cliente reserva V4 y después V5 en la franja A. |
| `[269]` | Franja A: Beta `2/1`. La unidad reservada no cuenta como libre en ese rango. |
| `[270]` | Sin fechas: Beta `2/1`, porque V4 ya está `Reservado` ahora. |
| `[272]` | Franja A con todo reservado: el Admin ve Beta `2/0`. |
| `[273]`, `[274]` | Franja A: el público y el cliente no reciben Beta. |
| `[275]`, `[276]` | Franja B, sin reservas: Beta `2/2` aunque V4 y V5 estén hoy `Reservado`. |
| `[277]`–`[279]` | Se cancelan las reservas y Beta vuelve a `2/2` sin fechas. |

Las reservas se cancelan antes de la limpieza (`[280]`–`[287]`), porque RF-01 no permite dar
de baja un vehículo con reservas vivas.

Ejecución aislada en Docker desde la raíz del repositorio:

```powershell
.\scripts\bruno-e2e.ps1 -Carpetas "4 - VEHICULOS","5 - MARCAS","6 - CONCESIONARIOS","11 - BUSQUEDAS"
```

## Límites conocidos

- La búsqueda por rango no comprueba el horario de oficina (decisión 8).
- Una unidad en `Mantenimiento` no cuenta como libre en ningún rango futuro, aunque fuera a
  salir del taller antes (decisión 4).
- La disponibilidad se calcula en el momento de la consulta. Entre buscar y reservar, otra
  persona puede ocupar la unidad; el alta de la reserva lo vuelve a comprobar con bloqueo y
  responde 409 si ya no está libre.
