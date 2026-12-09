# 📊 Decisiones de Diseño y Justificación Técnica: Apache Cassandra (RF-43 a RF-45)

**Proyecto:** API de Alquiler de Vehículos (`Alquiler-Vehiculos.slnx`)  
**Módulo:** Desarrollo Web en Entorno Servidor (2.º DAW · IES Luis Vives de Leganés)  
**Requisitos cubiertos:** **RF-39** (Agregación nocturna), **RF-43** (Eventos e indicadores), **RF-44** (Modelado guiado por consultas), **RF-45** (Pre-cálculo frente a cálculo bajo demanda), **RI-05** (Trazabilidad) y **CU-16** (Idempotencia ante reejecuciones).

---

## 1. Resumen Ejecutivo de Decisiones

Para cubrir la analítica histórica y los cuadros de mando de gestión de la flota sin penalizar el rendimiento de la base de datos transaccional (`PostgreSQL`), se ha integrado **Apache Cassandra 5.0** bajo el keyspace `alquiler_estadisticas` (`EstadisticasRepository` + `EstadisticasBackgroundWorker`). Todas las decisiones tomadas en esta capa responden a la naturaleza distribuida, orientada a columnas anchas y sin uniones (*joins*) de Cassandra.

---

## 2. Tabla de Decisiones Tomadas y Alternativas Descartadas

| Área de Decisión | Elección Adoptada | Alternativa Descartada | Justificación Técnica y Motivo |
| :--- | :--- | :--- | :--- |
| **Motor de Analítica y Series Temporales** | **Apache Cassandra 5.0** como almacén analítico desacoplado de PostgreSQL. | Ejecutar consultas `GROUP BY` y `COUNT` directamente sobre `AppDbContextUsuarios` (PostgreSQL). | Separar OLTP (PostgreSQL) de OLAP/series temporales (Cassandra) evita bloqueos de lectura en tablas críticas (`Reservas`, `Pagos`) y proporciona escrituras secuenciales de altísimo rendimiento (*append-only*) y lectura directa por partición. |
| **Metodología de Modelado (`RF-44`)** | **Query-Driven Design** (una tabla desnormalizada por cada pregunta de gestión). | Diseño relacional normalizado (3FN) con claves foráneas y agregaciones dinámicas. | Cassandra no soporta `JOIN` ni agregaciones arbitrarias eficientes entre particiones. Diseñar cada tabla a partir de la consulta exacta garantiza que toda lectura vaya directa a una única partición (`Partition Key`) sin escaneos completos (`ALLOW FILTERING`). |
| **Momento de Cálculo (`RF-45`)** | **Pre-cálculo asíncrono** mediante `EstadisticasBackgroundWorker` (`RF-39`), sirviendo datos ya agregados en `EstadisticasController`. | Cálculo en tiempo real en el momento de recibir la petición `GET /api/estadisticas/*`. | Garantiza tiempos de respuesta constantes (< 10 ms) en el panel de administración y responsabilidad independientemente del volumen histórico acumulado de reservas. |
| **Patrón de Exportación desde OLTP (`RI-05`)** | **Outbox de eventos analíticos** en PostgreSQL (`EventosExportacion` con estado `Pendiente`/`Exportado`) + *worker* en segundo plano. | Escritura dual síncrona (escribir en PostgreSQL y Cassandra dentro del controlador HTTP). | Evita el problema de la doble escritura distribuida: si Cassandra sufre una caída temporal o reinicio, la reserva o devolución en PostgreSQL no falla; los eventos quedan pendientes y se exportan en cuanto se recupera la conexión. |
| **Garantía de Idempotencia (`CU-16`)** | **Claves primarias deterministas** y registro de eventos procesados por identificador único (`EventoId`) y cubo temporal (`fecha_dia` / `anio_mes`). | Uso de columnas `COUNTER` de Cassandra o `INSERT` con `UUID()` aleatorio en cada ejecución. | Los contadores distribuidos de Cassandra no son idempotentes ante reintentos de red o reinicios del *worker* nocturno. Con claves deterministas y seguimiento de eventos exportados, ejecutar la tarea dos veces para el mismo día produce exactamente las mismas cifras sin duplicados. |
| **Granularidad de Partición (`Partition Key`)** | Particionado temporal acotado por **día** (`fecha_dia`) o **mes** (`anio_mes`, formato `YYYY-MM`). | Particionar solo por `categoria` o `modelo` sin componente temporal, o usar una única partición global. | Evita el antipatrón de **particiones ilimitadas (*unbounded partitions*)** que degradan la compactación de SSTables y la memoria heap de los nodos a lo largo de los años, manteniendo cada partición en un tamaño óptimo. |

---

## 3. Diseño Detallado del Modelo de Datos por Consulta (`RF-43` y `RF-44`)

Cada una de las preguntas de negocio exigidas por el enunciado determina la estructura exacta de su tabla en el keyspace `alquiler_estadisticas`:

### 3.1. Auditoría cronológica de hitos (`eventos_negocio_por_dia`)
* **Pregunta de gestión:** *¿Qué hitos de negocio (reserva creada, recogida, devolución, cancelación, taller) ocurrieron en una fecha concreta y sobre qué reserva/vehículo?* (`RI-05`).
* **Diseño de clave:** `PRIMARY KEY ((fecha_dia), fecha_evento, evento_id)` con `CLUSTERING ORDER BY (fecha_evento DESC, evento_id ASC)`.
* **Por qué:** `fecha_dia` acota la partición a un único día natural; `fecha_evento DESC` devuelve los acontecimientos ordenados del más reciente al más antiguo directamente desde disco sin ordenación en memoria; `evento_id` (identificador original de PostgreSQL) garantiza unicidad e idempotencia ante reintentos.

### 3.2. Modelo más reservado (`ranking_modelos_mensual`)
* **Pregunta de gestión:** *¿Cuál es el modelo de vehículo más demandado en un mes determinado?*
* **Diseño de clave:** `PRIMARY KEY ((anio_mes), marca_modelo)`.
* **Por qué:** Al consultar un mes (`anio_mes = '2026-12'`), Cassandra lee una sola partición con todos los modelos activos ese mes. Desnormalizamos `marca_nombre` y `modelo_nombre` en la propia fila para no tener que cruzar datos con MongoDB en tiempo de lectura.

### 3.3. Póliza de seguro más contratada (`ranking_polizas_mensual`)
* **Pregunta de gestión:** *¿Qué modalidad de póliza (Básica, Franquicia Reducida, Todo Riesgo) contratan más los clientes cada mes?*
* **Diseño de clave:** `PRIMARY KEY ((anio_mes), poliza_id)`.
* **Por qué:** Permite obtener el desglose mensual de contratación e ingresos por póliza en una única lectura de partición, conservando `poliza_nombre` como atributo desnormalizado para mantener trazabilidad incluso si la póliza se desactiva posteriormente en el catálogo (`RF-23`).

### 3.4. Categoría más alquilada por mes (`facturacion_categoria_mensual`)
* **Pregunta de gestión:** *¿Qué categoría comercial (`Suv`, `Hatchback`, `Furgoneta`, etc.) registra mayor volumen de alquileres y facturación por mes?*
* **Diseño de clave:** `PRIMARY KEY ((anio_mes), categoria)`.
* **Por qué:** Agrupa los alquileres efectivos y su importe acumulado por el enum `CategoriaVehiculo` dentro de la partición mensual `anio_mes`.

### 3.5. Ocupación diaria de la flota (`ocupacion_flota_diaria`)
* **Pregunta de gestión:** *¿Cuál ha sido la distribución operativa de la flota (`Disponible`, `Reservado`, `EnAlquiler`, `Mantenimiento`, `Retirado`) y su tasa de ocupación en una fecha?*
* **Diseño de clave:** `PRIMARY KEY ((fecha_dia), estado)`.
* **Por qué:** Registra la instantánea diaria consolidada de unidades por estado y el porcentaje de ocupación calculado, permitiendo analizar tendencias históricas sin reconstruir estados pasados a partir del log de transacciones.

---

## 4. Resiliencia, Idempotencia (`CU-16`) y Control de Acceso (`RF-46`)

1. **Idempotencia garantizada ante doble ejecución (`CU-16`):**
   - Cada evento generado en PostgreSQL recibe un `Id` único y pasa por la tabla puente `EventosExportacion`.
   - `EstadisticasBackgroundWorker` procesa los eventos en lotes idempotentes: antes de consolidar un evento en las tablas agregadas de Cassandra, registra su `evento_id` en `eventos_negocio_por_dia`. Si un reinicio del servidor provoca que la tarea nocturna vuelva a ejecutarse para el mismo día, los eventos ya aplicados se detectan y omiten, evitando cualquier duplicidad en los totales.
2. **Testabilidad sin dependencia del reloj (`RF-40`):**
   - La lógica de exportación y consolidación está encapsulada en un método público ejecutable bajo demanda desde `Alquiler-Vehiculos.Tests` contra un contenedor real de **Testcontainers Cassandra**, verificando tanto el cálculo correcto de métricas como la resistencia frente a ejecuciones duplicadas.
3. **Seguridad y privacidad (`RF-22` y `RF-46`):**
   - **Nunca** viajan a Cassandra datos sensibles de pago (ni números de tarjeta cifrados, ni últimos cuatro dígitos, ni datos personales de clientes); únicamente identificadores técnicos (`ReservaId`, `VehiculoId`), categorías, modelos, pólizas e importes agregados.
   - Los endpoints de consulta (`GET /api/estadisticas/*`) están protegidos mediante autorización JWT exclusivamente para los perfiles **Responsable** y **Administrador** (`401` sin token, `403` para clientes o trabajadores base).