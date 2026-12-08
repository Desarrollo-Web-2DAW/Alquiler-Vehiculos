# 💰 Estimación de Gastos en Producción y Desarrollo (RNF-08)

**Proyecto:** API de Alquiler de Vehículos (`Alquiler-Vehiculos.slnx`)  
**Módulo:** Desarrollo Web en Entorno Servidor (2.º DAW · IES Luis Vives de Leganés)  
**Requisito cubierto:** **RNF-08 (Estimación de gastos)** y apartado de **Entrega — Estimación de gastos en `docs/`**

---

## 1. Contexto y Dimensionamiento del Despliegue

Para estimar el presupuesto del despliegue en producción y su desarrollo inicial se ha tomado como referencia el escenario real del negocio descrito en el enunciado:

- **Modelo operativo:** Empresa de alquiler de vehículos con **una única oficina física** (Leganés, Madrid) y una flota media de **50 a 100 vehículos**.
- **Tráfico esperado:** Consultas públicas de catálogo y disponibilidad en tiempo real (apoyadas por caché distribuida en Redis), gestión interna concurrente de mostrador/taller vía WebSockets (SignalR), procesamiento de reservas/pagos y tareas periódicas en segundo plano (caducidad cada minuto, envío de correos y agregación nocturna).
- **Región de despliegue:** Unión Europea (`eu-west` / Frankfurt / Ámsterdam) para minimizar la latencia hacia Madrid y garantizar el cumplimiento normativo del **RGPD** sobre los datos personales y documentos (DNI/NIE/Pasaporte) de los clientes.

---

## 2. Gastos Recurrentes en Producción (OPEX Mensual)

La arquitectura políglota del proyecto requiere aprovisionar cómputo para la API y el cliente web, cuatro motores de persistencia/caché, almacenamiento persistente de imágenes y un proveedor de correo transaccional:

| Recurso / Servicio | Componente del Proyecto | Proveedor Elegido | Plan y Especificaciones Técnicas | Coste Mensual Est. |
| :--- | :--- | :--- | :--- | :---: |
| **Cómputo (API + Workers + Web)** | `Alquiler-Vehiculos.Back` y `Alquiler-Vehiculos.Clients` | **DigitalOcean** (App Platform / Droplet Dedicado) | **2 vCPU, 4 GB RAM**, 80 GB NVMe, certificado TLS/SSL automático, reinicio ante fallos y ejecución de contenedores Docker. | **24,00 €** |
| **Base de Datos Relacional** | PostgreSQL 17 (`alquiler` y `catalogo`) | **DigitalOcean Managed PostgreSQL** | **1 vCPU, 2 GB RAM, 25 GB SSD**, extensiones `btree_gist` habilitadas, copias de seguridad diarias automáticas y *point-in-time recovery*. | **18,00 €** |
| **Base de Datos Documental** | MongoDB 8.0 (`marcas` y modelos embebidos) | **MongoDB Atlas** | **Cluster Compartido / Dedicado Básico (M2 / Flex)**, 2 GB almacenamiento SSD, backups automatizados y alta disponibilidad. | **9,00 €** |
| **Caché Distribuida** | Redis 7.4 (`LruCacheService` + scripts Lua) | **Upstash / DigitalOcean Managed Redis** | **512 MB RAM**, persistencia AOF activada, soporte completo de scripts Lua atómicos y baja latencia (< 2 ms). | **8,00 €** |
| **Base de Datos Analítica** | Apache Cassandra 5.0 (`alquiler_estadisticas`) | **DataStax Astra DB** | **Plan Serverless (Pago por uso)**, incluye cuota inicial gratuita y margen hasta 25 millones de lecturas/escrituras mensuales y 10 GB. | **10,00 €** |
| **Almacenamiento de Archivos** | Fotografías de flota (`RF-48`) | **DigitalOcean Spaces / AWS S3** | **250 GB de almacenamiento** de objetos + 1 TB de transferencia saliente con CDN integrada para servir imágenes del catálogo. | **5,00 €** |
| **Correo Transaccional (SMTP)** | `EmailBackgroundWorker` (`RF-34` a `RF-36`) | **Amazon SES / Resend** | **Plan Básico (hasta 50.000 correos/mes)** con autenticación SPF, DKIM y DMARC para evitar bandeja de spam. | **5,00 €** |
| **TOTAL OPEX MENSUAL** | **Infraestructura completa operativa en producción** | — | — | **79,00 € / mes** |

> **Nota sobre equivalencia de divisas:** Los precios de proveedores cloud facturados en USD se han convertido aplicando una paridad conservadora ($1\text{ USD} \approx 0,92\text{ €}$) e incluyendo margen operativo.

---

## 3. Justificación de los Proveedores Elegidos

1. **DigitalOcean (Cómputo, PostgreSQL y Spaces):** Ofrece tarifas planas predecibles sin cargos ocultos por tráfico interno dentro de la misma VPC, soporte nativo para imágenes Docker multi-etapa y bases de datos PostgreSQL gestionadas donde es posible activar la extensión `btree_gist` necesaria para la restricción de exclusión de reservas (`RNF-01`).
2. **MongoDB Atlas y DataStax Astra DB:** Evitan el coste de administración de clústeres NoSQL propios en máquinas virtuales dedicadas, permitiendo empezar con planes gestionados ligeros ajustados al volumen real del catálogo de marcas y las estadísticas diarias precalculadas.
3. **Upstash / Managed Redis:** Proporciona compatibilidad total con `StackExchange.Redis` y ejecución de scripts Lua (`EVAL`) para la invalidación atómica por etiquetas sin necesidad de mantener un servidor dedicado.
4. **Amazon SES / Resend:** Coste muy reducido por volumen de envío y alta entregabilidad para los 11 tipos de notificaciones transaccionales del ciclo de vida de la reserva.

---

## 4. Partidas Excluidas del Presupuesto Base de Producción

Para mantener la transparencia financiera, se detallan los conceptos operativos externos que **no** están incluidos en los **79,00 €/mes** de infraestructura cloud:

- **Dominio y gestión DNS:** Registro anual de dominio corporativo (`.es` o `.com`), estimado en **~12,00 €/año** (~1,00 €/mes prorrateado).
- **Comisiones de pasarela de pago bancaria:** El cobro con tarjeta de crédito (`RF-21`/`RF-22`) en producción a través de un PSP real (Stripe, Redsys o Adyen) conlleva una comisión variable por operación exitosa (habitualmente entre **1,4 % + 0,25 €** por transacción con tarjetas europeas) y coste cero en devoluciones/reembolsos según tarifa.
- **Monitorización APM y agregación de logs externos:** El sistema utiliza `Serilog` e `ILogger` (`RNF-09`) volcando a salida estándar de contenedor sin coste adicional; la contratación de plataformas externas (Datadog, New Relic o Sentry de pago) queda fuera del presupuesto inicial.

---

## 5. Proyección de Costes Operativos ante Escalado

Si la empresa experimenta un crecimiento de demanda (por ejemplo, apertura de **2 nuevas oficinas**, ampliación de flota a **300–500 vehículos** o picos estacionales de verano), la arquitectura permite escalar sin rediseñar el código:

| Escenario de Escalado | Ajustes Técnicos Necesarios | Incremento Mensual | Nuevo Total OPEX |
| :--- | :--- | :---: | :---: |
| **Nivel 1 · Alta Disponibilidad (2 réplicas API)** | Duplicar instancia de cómputo (`2 × 2 vCPU / 4 GB`) + Balanceador de carga gestionado (`+12,00 €`) + ampliar PostgreSQL a `4 GB RAM / 50 GB SSD` (`+18,00 €`). | **+54,00 € / mes** | **133,00 € / mes** |
| **Nivel 2 · Expansión Multi-Oficina (500+ vehículos)** | Cómputo autoescalable (`3 instancias`), PostgreSQL con réplica de lectura (`65,00 €`), MongoDB Atlas M10 dedicado (`52,00 €`), Redis `2 GB` (`22,00 €`), Cassandra bajo mayor volumen (`25,00 €`) y envío de hasta 200.000 emails/mes (`18,00 €`). | **+175,00 € / mes** | **254,00 € / mes** |

---

## 6. Estimación de Costes de Desarrollo (CAPEX · Equipo de 7 Desarrolladores Junior)

> **Nota metodológica:** A diferencia del coste operativo recurrente en producción (OPEX), la inversión en recursos humanos forma parte del coste inicial de desarrollo (CAPEX). Para su cálculo se toma como referencia el **XVIII Convenio Colectivo Estatal de Empresas de Consultoría y Estudios de Mercado (TIC)** en España para un perfil de *Programador Junior* (Grupo E / D, Nivel 1).

### 6.1. Cálculo del Coste Salarial por Perfil

- **Salario bruto anual base:** 21.000,00 €/año (1.750,00 €/mes en 12 pagas prorrateadas).
- **Coste empresa (Seguridad Social + contingencias, ~32 %):** 2.310,00 €/mes por desarrollador.
- **Equipo total:** 7 desarrolladores junior.
- **Coste mensual total del equipo:** **16.170,00 €/mes** ($7 \times 2.310,00\text{ €}$).

### 6.2. Escenarios Estimados según Duración y Dedicación

Dado el alcance técnico del sistema (arquitectura multicapa en .NET 10, persistencia políglota con PostgreSQL, MongoDB, Cassandra y Redis, seguridad JWT/RBAC, SignalR, MailKit, contenerización Docker y suites de testing con NUnit, Testcontainers y Bruno), se contemplan los siguientes escenarios de ejecución:

| Escenario de Desarrollo | Dedicación | Horas Totales Equipo | Coste Salarial Total (CAPEX) |
| :--- | :--- | :---: | :---: |
| **Sprint Intensivo (2 meses)** | Jornada completa (40 h/sem) | ~2.240 h | **32.340,00 €** |
| **Desarrollo Estándar + QA (3 meses)** | Jornada completa (40 h/sem) | ~3.360 h | **48.510,00 €** |
| **Proyecto Académico / Parcial (3 meses)** | Media jornada (20 h/sem) | ~1.680 h | **24.255,00 €** |

---

## 7. Consolidado Presupuestario Total (CAPEX + Primer Año OPEX)

| Partida Presupuestaria | Naturaleza | Escenario 2 Meses | Escenario 3 Meses |
| :--- | :---: | :---: | :---: |
| **Equipo de Desarrollo (7 Desarrolladores Junior)** | CAPEX | 32.340,00 € | 48.510,00 € |
| **Entorno Cloud de Pruebas / Staging** | CAPEX | 100,00 € | 150,00 € |
| **Operación en Producción (Año 1 · 12 × 79,00 €/mes)** | OPEX | 948,00 € | 948,00 € |
| **Dominio Corporativo (Registro anual `.es` / `.com`)** | OPEX | 12,00 € | 12,00 € |
| **PRESUPUESTO TOTAL ESTIMADO (AÑO 1)** | **CAPEX + OPEX** | **33.400,00 €** | **49.620,00 €** |