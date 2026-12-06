# Código ACRISS: validación y mapeo al modelo de vehículo

RF-03 exige que cada vehículo tenga un código ACRISS de cuatro letras, donde cada posición
representa un atributo distinto. En el alta y la modificación (`POST` y `PUT /api/Vehiculo`)
el ACRISS es la **única fuente** de la que se obtienen la categoría de negocio, la transmisión
y el combustible: no se envían por separado. Así el modelo no puede guardar datos
incoherentes con su propio código.

- Validación: `CreateVehiculoValidator` y `UpdateVehiculoValidator`.
- Mapeo: `VehiculoMapper` (`ObtenerTipoCarroceria`, `ObtenerTipoTransmision`, `ObtenerTipoCombustible`).
- Enums del catálogo ACRISS: `Models/Vehiculo/Enums/ACRISS/`.
- Enums del modelo: `TipoCarroceria` (la `Categoria` de negocio), `TipoTransmision` y `TipoCombustible`.

El código debe cumplir `^[A-Z]{4}$`: exactamente cuatro letras en mayúsculas. Cualquier letra
fuera de lo admitido en su posición se rechaza con **400 Bad Request**.

## Decisión: esquema cerrado de combustibles

RF-04 define el combustible como un conjunto **cerrado de cuatro valores**: `Gasolina`,
`Diesel`, `Hibrido` y `Electrico`. La cuarta letra del ACRISS tiene más valores, así que hay
que decidir qué hacer con los que no encajan.

| Letras | Significado ACRISS | Decisión | Motivo |
|---|---|---|---|
| R, N | Combustible sin especificar | **Se rechazan (400)** | El combustible es un dato obligatorio del vehículo. Aceptarlas obligaría a inventar un valor (antes se guardaba `Gasolina` por defecto), y el vehículo aparecería en búsquedas por un combustible que nadie ha indicado. |
| A, B | Hidrógeno | **Se rechazan (400)** | El hidrógeno no forma parte del esquema cerrado de RF-04, y la flota no contempla vehículos de hidrógeno. Clasificarlo como `Electrico` confundiría al cliente: un vehículo de pila de combustible no se recarga en un enchufe. Tampoco se amplía el enum, para no salir del conjunto que fija el enunciado. |

Mensajes que devuelve la API (`VehiculoError`):

- `CombustibleSinEspecificar`: *"El código ACRISS debe especificar el combustible del vehículo: R y N (sin especificar) no están permitidos."*
- `CombustibleNoContemplado`: *"El combustible del código ACRISS no está contemplado en la flota: A y B (hidrógeno) no están permitidos."*

Consecuencia: el ejemplo `CCMR` (combustible sin especificar) deja de ser un código admitido
para dar de alta un vehículo en esta flota.

## Posición 1: categoría ACRISS

Solo se valida que la letra pertenezca a `AcrissCategoria`. No se transforma en ningún campo
del modelo: queda dentro del código completo y sirve para comparar vehículos equivalentes
(dos unidades con el mismo código son intercambiables aunque sean de marcas distintas).

| Letra | Categoría | Letra | Categoría |
|---|---|---|---|
| M | Mini | N | Mini Elite |
| E | Económico | H | Económico Elite |
| C | Compacto | D | Compacto Elite |
| I | Intermedio | J | Intermedio Elite |
| S | Estándar | R | Estándar Elite |
| F | Grande | G | Grande Elite |
| P | Premium | U | Premium Elite |
| L | Lujo | W | Lujo Elite |
| O | Sobredimensionado | X | Especial |

Esta letra **no** es la `Categoria` de negocio: el enunciado la llama categoría ACRISS, y la
de negocio sale de la segunda posición.

## Posición 2: tipo de vehículo → `Categoria` de negocio

La segunda letra determina la `Categoria` (enum `TipoCarroceria`). Las equivalencias marcadas
como *Enunciado* vienen de la tabla de RF-03. Las marcadas como *Ampliación* son decisiones
propias para no rechazar tipos válidos de ACRISS: se asignan a la categoría de negocio con
el uso más parecido.

| Letra | Tipo ACRISS | `Categoria` | Origen | Lógica |
|---|---|---|---|---|
| B | 2-3 puertas | Hatchback | Enunciado | ACRISS no tiene letra de hatchback; se codifica por número de puertas. |
| C | 2/4 puertas | Hatchback | Enunciado | Ídem. |
| D | 4-5 puertas | Hatchback | Enunciado | Ídem. |
| L | Berlina | Sedan | Enunciado | |
| W | Familiar | Familiar | Enunciado | |
| E | Coupé | Coupe | Enunciado | |
| T | Descapotable | Descapotable | Enunciado | |
| M | Monovolumen | Monovolumen | Enunciado | |
| F | SUV | Suv | Enunciado | |
| J | Todo terreno abierto | TodoTerreno | Enunciado | |
| K | Furgoneta comercial | Furgoneta | Enunciado | |
| V | Furgoneta de pasajeros | Furgoneta | Ampliación | Misma carrocería que una furgoneta, con plazas. |
| H | Autocaravana | Furgoneta | Ampliación | Se construye sobre chasis de furgoneta. |
| R | Recreativo | Furgoneta | Ampliación | Vehículo grande de ocio, el más cercano es la furgoneta. |
| G | Crossover | Suv | Ampliación | SUV de carrocería compacta. |
| P | Pickup de cabina simple | TodoTerreno | Ampliación | Tracción y uso fuera de carretera. |
| Q | Pickup de doble cabina | TodoTerreno | Ampliación | Ídem. |
| N | Roadster | Descapotable | Ampliación | Biplaza descapotable. |
| S | Deportivo | Coupe | Ampliación | Los deportivos suelen tener carrocería coupé. |

Letras rechazadas en esta posición:

- **Y** (dos ruedas): el enunciado excluye las motos de la flota.
- **Z** (oferta especial) y **X** (especial): son códigos comerciales sin carrocería
  definida, así que no se les puede asignar una `Categoria`.

## Posición 3: transmisión y tracción → `Transmision`

El modelo solo distingue `Manual` y `Automatica`. La tracción (4WD o AWD) queda registrada
en el propio código ACRISS.

| Letras | Significado ACRISS | `Transmision` |
|---|---|---|
| M, N, C | Manual (sin tracción definida, 4WD, AWD) | Manual |
| A, B, D | Automática (sin tracción definida, 4WD, AWD) | Automatica |
| Q, H, F | Automatización de nivel 3, 4 y 5 | Automatica |

Los niveles de automatización implican una caja automática: no existe conducción automatizada
con cambio manual.

## Posición 4: combustible y climatización → `Combustible`

El aire acondicionado no tiene campo propio en el modelo: queda registrado en el código ACRISS.

| Letras | Significado ACRISS | `Combustible` | Lógica |
|---|---|---|---|
| V, Z | Gasolina con o sin aire | Gasolina | Equivalencia directa. |
| D, Q | Diésel con o sin aire | Diesel | Equivalencia directa. |
| H | Híbrido | Hibrido | Equivalencia directa. |
| I | Híbrido enchufable | Hibrido | Sigue siendo híbrido; el esquema no distingue el enchufable. |
| E, C | Eléctrico | Electrico | Equivalencia directa (el enunciado da ambas letras como eléctrico). |
| L, S | GLP o gas comprimido con o sin aire | Gasolina | Los vehículos de GLP/GNC son bifuel: motor de gasolina con un segundo depósito de gas, y arrancan y funcionan también con gasolina. |
| M, F | Multicombustible con o sin aire | Gasolina | Los flex-fuel admiten gasolina; es el combustible común a todos ellos. |
| U, X | Etanol con o sin aire | Gasolina | Los motores de etanol son motores de gasolina adaptados y repostan en la misma red. |
| R, N | Combustible sin especificar | **Rechazado (400)** | Ver la decisión anterior. |
| A, B | Hidrógeno | **Rechazado (400)** | Ver la decisión anterior. |

La letra `U` (etanol con aire) no aparece en la tabla del enunciado, pero sí en la matriz
ACRISS oficial; se admite siguiendo la nota del enunciado sobre contrastar esta posición con
la matriz oficial.

## Pruebas que cubren estas reglas

- `VehiculoMapperTests`: equivalencia de cada letra en cada posición, errores específicos de
  R/N y A/B, y que validadores y mapper aceptan exactamente las mismas letras.
- `CreateVehiculoValidatorTests`: los nueve ejemplos de la tabla de RF-03 se aceptan.
- `CreateVehiculoValidatorTests` y `UpdateVehiculoValidatorTests`: R/N/A/B se rechazan con
  su mensaje específico.
- `VehiculoErrorTests`: código y mensaje de `CombustibleSinEspecificar` y `CombustibleNoContemplado`.
