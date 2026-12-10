# 🚗 API de Alquiler de Vehículos · Práctica 4 (UD02)

> **Plataforma integral de gestión y reserva de flotas de vehículos** construida con arquitectura modular en **.NET 10**, persistencia políglota (**PostgreSQL, MongoDB, Redis y Apache Cassandra**), comunicación en tiempo real (**SignalR**), correo resiliente (**Transactional Outbox**) y testing automatizado en 3 niveles.

## 🚀 Arranque de la API

Abre **Docker Desktop** y la **terminal de Rider (PowerShell)** en la **raíz del repositorio**, donde están `README.md`, `compose.yaml` y `docker-compose.prod.yml`. **No ejecutes estos comandos desde `docs` ni desde `Alquiler-Vehiculos.Back`.**

### Desarrollo — arranque rápido

Solo la primera vez, **si no tienes ya `.env`**:

```powershell
Copy-Item .env.example .env
notepad .env
```

Configura las claves y `EMAIL_PASSWORD` según la plantilla. **El correo también se envía de verdad en desarrollo.** Después arranca la API y las cuatro bases de datos:

```powershell
docker compose -f compose.yaml up -d --build
```

Espera al arranque de las dependencias y abre **http://localhost:8080/swagger**. La API está por defecto en **http://localhost:8080**.

```powershell
# Estado y logs de la API
docker compose -f compose.yaml ps
docker compose -f compose.yaml logs -f api

# Detener conservando los datos
docker compose -f compose.yaml down
```

### Producción — arranque rápido

Prepara el `.env` de producción a partir de `.env.prod.example`, preferiblemente en una carpeta de despliegue separada con los archivos del proyecto. **No sobrescribas tu `.env` de desarrollo.** Solo si no existe `.env` en esa carpeta:

```powershell
Copy-Item .env.prod.example .env
notepad .env
```

Sustituye los secretos de ejemplo y configura SMTP, dominio y origen permitido antes de arrancar:

```powershell
docker compose -f docker-compose.prod.yml up -d --build

# Estado y logs de la API
docker compose -f docker-compose.prod.yml ps
docker compose -f docker-compose.prod.yml logs -f api

# Detener conservando los datos
docker compose -f docker-compose.prod.yml down
```

La API está por defecto en **http://localhost:5000**. El modo `Production` **no configura por sí solo un dominio público ni HTTPS**.

> Los puertos se configuran mediante `API_PORT` en `.env`. Nunca subas `.env` a Git. **No añadas `-v` a `down` si quieres conservar los datos.** Para la demostración en desarrollo, arranca únicamente el modo de desarrollo. Consulta [Instalación y Ejecución](#-instalación-y-ejecución) para la explicación detallada, servicios y ejecución local sin contenedor de API.

---

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![C#](https://img.shields.io/badge/C%23-14.0-239120?style=for-the-badge&logo=csharp)](https://learn.microsoft.com/dotnet/csharp/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?style=for-the-badge&logo=postgresql)](https://www.postgresql.org/)
[![MongoDB](https://img.shields.io/badge/MongoDB-8.0-47A248?style=for-the-badge&logo=mongodb)](https://www.mongodb.com/)
[![Redis](https://img.shields.io/badge/Redis-7.4-DC382D?style=for-the-badge&logo=redis)](https://redis.io/)
[![Cassandra](https://img.shields.io/badge/Cassandra-5.0-1287B1?style=for-the-badge&logo=apachecassandra)](https://cassandra.apache.org/)
[![Docker](https://img.shields.io/badge/Docker-2496ED?style=for-the-badge&logo=docker)](https://www.docker.com/)
[![NUnit](https://img.shields.io/badge/Tests_NUnit-8CBE2D?style=for-the-badge)](https://nunit.org/)
[![Bruno](https://img.shields.io/badge/API_Tests-Bruno_CLI-F4AA41?style=for-the-badge)](https://www.usebruno.com/)

---

## 📋 Tabla de Contenidos

- [🚀 Arranque de la API](#-arranque-de-la-api)
  - [Desarrollo — arranque rápido](#desarrollo--arranque-rápido)
  - [Producción — arranque rápido](#producción--arranque-rápido)
- [🎯 Descripción](#-descripción)
- [🛠 Tecnologías](#-tecnologías)
- [🏗 Arquitectura](#-arquitectura)
- [✨ Características](#-características)
- [🧠 Decisiones de Diseño Tomadas](#-decisiones-de-diseño-tomadas)
- [📁 Estructura del Proyecto](#-estructura-del-proyecto)
- [🚀 Instalación y Ejecución](#-instalación-y-ejecución)
  - [Docker Compose — Desarrollo (Recomendado)](#docker-compose--desarrollo-recomendado)
  - [Despliegue en Producción](#despliegue-en-producción)
  - [Ejecución Local](#ejecución-local)
  - [Variables de Entorno](#variables-de-entorno)
- [🧪 Testing y Trazabilidad de Requisitos](#-testing-y-trazabilidad-de-requisitos)
  - [Pruebas Unitarias e Integración (NUnit + Testcontainers)](#pruebas-unitarias-e-integración-nunit--testcontainers)
  - [Pruebas de Almacenamiento (Storage Tests)](#pruebas-de-almacenamiento-storage-tests)
  - [Pruebas End-to-End (Bruno CLI)](#pruebas-end-to-end-bruno-cli)
  - [Matriz de Trazabilidad (RF / RI / RNF / CU)](#matriz-de-trazabilidad-rf--ri--rnf--cu)
- [📡 API REST y Perfiles](#-api-rest-y-perfiles)
- [🔄 Flujo GitFlow y Panel Kanban](#-flujo-gitflow-y-panel-kanban)
- [👥 Equipo y Reparto de Trabajo](#-equipo-y-reparto-de-trabajo)

---

## 🎯 Descripción

**Alquiler-Vehiculos** es una solución backend completa desarrollada en **ASP.NET Core 10** para digitalizar la operativa de una empresa de alquiler de vehículos con sede única en **Leganés (Madrid)**. El sistema expone toda la lógica de negocio mediante una **API REST** segura, acompañada de un cliente ligero **HTML + JavaScript** (`clients/index.html`) conectado en tiempo real mediante **SignalR**.

- ✅ **Persistencia políglota real:** PostgreSQL 17 (2 bases de datos), MongoDB 8.0, Redis 7.4 y Apache Cassandra 5.0
- ✅ **Concurrencia garantizada a nivel de motor:** Restricción declarativa `EXCLUDE USING gist` en PostgreSQL + bloqueo optimista `xmin`
- ✅ **Validación algorítmica rigurosa:** Matrículas españolas (`1234BCD`), DNI, NIE, Pasaporte MRZ (OACI Doc 9303), clasificación oficial ACRISS y Luhn
- ✅ **Seguridad financiera:** Cifrado AES-256-GCM para tarjetas de crédito y prohibición estricta de almacenamiento de CVC
- ✅ **Resiliencia asíncrona:** Patrón *Transactional Outbox* con clave de idempotencia para correo electrónico y *workers* desacoplados del reloj
- ✅ **Pirámide completa de testing:** Pruebas unitarias, integración con contenedores reales (**Testcontainers**) y E2E con **Bruno CLI**

---

## 🛠 Tecnologías

### Backend y Persistencia
| Tecnología | Propósito |
|------------|-----------|
| **ASP.NET Core 10 (C#)** | Framework principal de la API REST, Middleware y Background Workers |
| **Entity Framework Core 10** | ORM relacional para los contextos `alquiler` y `catalogo` |
| **PostgreSQL 17** | Almacenamiento ACID de usuarios, oficina, reservas, pagos, flota y taller |
| **MongoDB 8.0** | Catálogo documental de marcas con colección embebida de modelos |
| **Redis 7.4** | Caché distribuida con política LRU propia e invalidación atómica por tags (Lua) |
| **Apache Cassandra 5.0** | Almacén histórico de eventos y tablas precalculadas de analítica |
| **ASP.NET Core Identity + JWT** | Autenticación *stateless* con claims de dominio y autorización por 5 perfiles |
| **SignalR** | Notificaciones en tiempo real por WebSockets para el personal de oficina |
| **MailKit (SMTP real)** | Envío de correo HTML transaccional real mediante patrón Outbox (todos los entornos) |
| **CSharpFunctionalExtensions** | Patrón `Result<T, DomainError>` mapeado a `ProblemDetails` (RFC 7807) |
| **Serilog** | Logging estructurado con enmascaramiento de datos sensibles |
| **Swagger / OpenAPI (`Swashbuckle`)** | Documentación interactiva con autenticación JWT Bearer en `/swagger` |

### Cliente SignalR y Testing / DevOps
| Tecnología | Propósito |
|------------|-----------|
| **HTML + JS (`clients/index.html`)** | Cliente web ligero para probar notificaciones SignalR en vivo (`@microsoft/signalr`) |
| **NUnit + Moq + FluentAssertions** | Pruebas unitarias y de integración expresivas |
| **Testcontainers** | Levanta PostgreSQL, MongoDB, Redis y Cassandra reales en contenedores durante los tests |
| **Bruno CLI (`@usebruno/cli`)** | Ejecución automatizada de colecciones de pruebas E2E sobre la API |
| **Docker & Docker Compose** | Orquestación completa en desarrollo y compilación *multi-stage* en producción |

---

## 🏗 Arquitectura

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                        ALQUILER DE VEHÍCULOS · UD02                         │
│                         ARQUITECTURA DEL SISTEMA                            │
└─────────────────────────────────────────────────────────────────────────────┘

                                    │
        ┌───────────────────────────┴───────────────────────────┐
        │                  CONSUMIDORES / CLIENTES              │
        │   ┌─────────────────────┐   ┌─────────────────────┐   │
        │   │ Cliente SignalR JS  │   │  Bruno CLI / Apps   │   │
        │   │  (HTML + @signalr)  │   │  HTTP REST + JWT    │   │
        │   └──────────┬──────────┘   └──────────┬──────────┘   │
        └──────────────┼─────────────────────────┼──────────────┘
                       │ WebSockets + HTTP       │ HTTP REST
                       ▼                         ▼
┌─────────────────────────────────────────────────────────────────────────────┐
│                    ALQUILER-VEHICULOS.BACK (.NET 10)                        │
│  ┌───────────────────────────────────────────────────────────────────────┐  │
│  │   Controllers REST (/api/*)   ·   SignalR Hub (/hubs/notificaciones)  │  │
│  └───────────────────────────────────┬───────────────────────────────────┘  │
│                                      ▼                                      │
│  ┌───────────────────────────────────────────────────────────────────────┐  │
│  │        Servicios de Dominio, Validadores y Transacciones Taller       │  │
│  │        (Result Pattern · Luhn · AES-256-GCM · ACRISS · DNI/NIE/MRZ)   │  │
│  └──────┬───────────────────┬──────────────────┬──────────────────┬──────┘  │
│         │                   │                  │                  │         │
│         ▼                   ▼                  ▼                  ▼         │
│  ┌─────────────┐     ┌─────────────┐    ┌─────────────┐    ┌─────────────┐  │
│  │ PostgreSQL  │     │   MongoDB   │    │    Redis    │    │  Cassandra  │  │
│  │ (alquiler & │     │  (marcas y  │    │ (Caché LRU  │    │ (Analítica  │  │
│  │  catalogo)  │     │  modelos)   │    │  + Lua)     │    │  histórica) │  │
│  │ Puerto 5432 │     │ Puerto 27017│    │ Puerto 6379 │    │ Puerto 9042 │  │
│  └──────▲──────┘     └─────────────┘    └──────▲──────┘    └──────▲──────┘  │
│         │                                      │                  │         │
│  ┌──────┴──────────────────────────────────────┴──────────────────┴──────┐  │
│  │  Background Workers: Caducidad (1 min) · Email Outbox · Estadísticas  │  │
│  └───────────────────────────────────┬───────────────────────────────────┘  │
└──────────────────────────────────────┼──────────────────────────────────────┘
                                       ▼
                        ┌─────────────────────────────┐
                        │   Servidor SMTP real (TLS)  │
                        │  smtp.gmail.com:587         │
                        └─────────────────────────────┘
```

### Capas de la Aplicación

```
    ┌─────────────────────────────────────────────────────────────┐
    │              PRESENTACIÓN Y TIEMPO REAL                     │
    │   Controllers/  ·  Hubs/NotificacionesHub  ·  Clients/      │
    └──────────────────────────────┬──────────────────────────────┘
                                   ▼
    ┌─────────────────────────────────────────────────────────────┐
    │           APLICACIÓN, VALIDACIÓN Y COORDINACIÓN             │
    │   Services/  ·  Validators/  ·  Mappers/  ·  Workers/       │
    └──────────────────────────────┬──────────────────────────────┘
                                   ▼
    ┌─────────────────────────────────────────────────────────────┐
    │              DOMINIO Y CONTRATOS DE ERROR                   │
    │   Models/  ·  Enums/  ·  Errors/ (Result Pattern RFC 7807)  │
    └──────────────────────────────┬──────────────────────────────┘
                                   ▼
    ┌─────────────────────────────────────────────────────────────┐
    │          INFRAESTRUCTURA Y PERSISTENCIA POLÍGLOTA           │
    │   PostgreSQL (2 BDs) · MongoDB · Redis LRU · Cassandra · FS │
    └─────────────────────────────────────────────────────────────┘
```

---

## ✨ Características

### 🚘 Catálogo, Flota ACRISS y Taller
- Alta, consulta, modificación y baja lógica sincronizada (`Estado = Retirado` y `Activo = false`) con IDs cortos de **11 caracteres** estilo YouTube.
- Doble clasificación oficial **ACRISS** de 4 letras con derivación automática de la `Categoria` comercial (9 categorías reales cubiertas en semilla).
- Búsqueda de disponibilidad agrupada por modelo/categoría y rango de fechas, ocultando modelos agotados al cliente público pero mostrándolos a cero al personal.
- Gestión de **partes de taller** exclusivos para trabajadores de tipo `Mecanico`, impidiendo dejar reservas vivas sin resolver (`409 Conflict` o reasignación/cancelación guiada).

### 📅 Reservas, Tarifas y Pagos Seguros
- Creación de reservas por **matrícula concreta** o por **categoría** con asignación automática inmediata.
- Snapshot inmutable de tarifas al reservar, cálculo automático de recargo del **25 % para conductores menores de 25 años** en la fecha de recogida y rechazo a menores de 18 años.
- Pago exclusivo con **tarjeta de crédito** validada por **Luhn**, cifrada mediante **AES-256-GCM** y sin almacenar jamás el CVC.
- Máquina de estados auditada (`Pendiente`, `Confirmada`, `EnCurso`, `Finalizada`, `Caducada`, `Cancelada`, `NoPresentado`) con caducidad automática tras 30 minutos sin pago.

### 📡 Tiempo Real, Correo Resiliente y Analítica
- Notificaciones instantáneas al personal de oficina vía **SignalR** ante nuevas reservas, cambios de estado, entradas/salidas de taller y retrasos en devoluciones.
- **11 plantillas HTML de correo** procesadas en segundo plano con patrón *Transactional Outbox*, clave de idempotencia y reintentos con *backoff* exponencial.
- Exportación de hitos de negocio a **Apache Cassandra** con tablas precalculadas idempotentes para cuadros de mando.

---

## 🧠 Decisiones de Diseño Tomadas

En cumplimiento de los requisitos de arquitectura y memoria técnica, se justifican las principales elecciones frente a sus alternativas:

| Decisión | Elección adoptada | Alternativa descartada | Motivo y justificación |
| :--- | :--- | :--- | :--- |
| **Persistencia Políglota** | PostgreSQL (`alquiler` y `catalogo`), MongoDB (`marcas`), Redis (`caché`) y Cassandra (`estadísticas`). | Monolito en una sola BD relacional. | Cada motor resuelve su carga óptima: integridad ACID y exclusión temporal en PostgreSQL, jerarquía documental embebida en MongoDB, latencia sub-milisegundo en Redis y series temporales precalculadas en Cassandra. |
| **Concurrencia de Reservas (RNF-01)** | **Enfoque mixto**: transacción + versión optimista (`xmin`) + restricción declarativa `EXCLUDE USING gist` en PostgreSQL. | Bloqueo optimista solo en aplicación o aislamiento `Serializable`. | Evita condiciones de carrera incluso con múltiples instancias desplegadas; el motor PostgreSQL impide físicamente solapar dos reservas activas del mismo vehículo (`23P01` $\rightarrow$ `409 Conflict` con alternativos). |
| **Modelo de Permisos (RF-46)** | JWT *stateless* con claims de dominio (`cliente_id`, `trabajador_id`, `tipo_trabajador`) y políticas declarativas por rol. | Consultar la base de datos en cada petición para verificar propiedad o especialidad. | Reduce latencia en cada endpoint y permite distinguir en memoria entre `Publico`, `Cliente` (solo recursos propios), `Trabajador` (`Operaciones` vs `Mecanico`), `Responsable` y `Administrador`. |
| **DTO vs Entidades (RF-28)** | Contratos `Create*Dto`, `Update*Dto` y `*Dto` separados de las entidades de persistencia. | Exponer entidades de EF Core/Mongo directamente en los controladores. | Previene ataques de *over-posting*, oculta columnas sensibles (`NumeroTarjetaCifrado`, `ClaveHash`, `xmin`) y desacopla la evolución del esquema de la API pública. |
| **Resiliencia de Correo (RF-35, CU-17)** | Patrón **Transactional Outbox** (`CorreosPendientes` + `EmailBackgroundWorker`) con `ClaveIdempotencia`. | Envío SMTP síncrono dentro de la petición HTTP. | Si el servidor SMTP cae, la reserva no se bloquea ni falla; al recuperarse el servicio se envía exactamente un correo por evento. |
| **Invalidación de Caché (RNF-02)** | `LruCacheService` sobre Redis con etiquetas y **scripts Lua atómicos**. | `IMemoryCache` local o `KEYS *` en Redis. | Permite invalidar en $O(1)$ todas las búsquedas de disponibilidad afectadas tras una reserva o cancelación sin bloquear el servidor Redis. |

---

<<<<<<< HEAD
1. `InitializeStorage` prepara `uploads` y, en `Development`, copia desde
   `SeedImages` solo las imágenes que todavía no existen. **No borra** los archivos
   almacenados. Las fotos de vehículos retirados se conservan en el histórico; las
   fotos sustituidas o de altas fallidas se borran al momento (ver `docs/Anexo/controllers-catalogo.md`).
2. `InitializeCatalogoAsync` aplica las migraciones pendientes del contexto del
   catálogo y, solo en `Development`, ejecuta las semillas en orden: fotos, marcas,
   concesionarios y vehículos. El índice de marcas de MongoDB se sigue creando
   después, desde `Program.cs`, sin borrar documentos.
=======
## 📁 Estructura del Proyecto
>>>>>>> dev

```
Alquiler-Vehiculos/
│
├── 📄 ARCHIVOS DE ORQUESTACIÓN Y SOLUCIÓN
│   ├── Alquiler-Vehiculos.slnx                # Solución .NET 10
│   ├── compose.yaml                           # Entorno completo Docker Compose
│   ├── Directory.Build.targets                # Configuración común de compilación
│   └── .gitignore                             # Exclusiones Git
│
├── 📁 Alquiler-Vehiculos.Back/                # API REST Principal (.NET 10)
│   ├── Program.cs                             # Punto de entrada, middlewares y seeders
│   ├── Dockerfile                             # Build multi-stage (SDK -> aspnet-chiseled)
│   ├── appsettings.json / Development / Production
│   │
│   ├── 🗂 Cache/                              # Caché LRU distribuida en Redis
│   │   ├── LruCacheService.cs
│   │   ├── RedisCacheStore.cs                 # Ejecución de scripts Lua atómicos
│   │   └── CachePruneService.cs
│   │
│   ├── 🗂 Controllers/                        # Endpoints REST agrupados por dominio
│   │   ├── Analytics/EstadisticasController.cs
│   │   ├── Oficina/OficinaController.cs
│   │   ├── Pagos/PagosController.cs
│   │   ├── Poliza/PolizaController.cs
│   │   ├── Reservas/ReservasController.cs & ExtraController.cs
│   │   ├── Usuario/AuthController.cs, UsersController.cs, ClientesController.cs, TrabajadorController.cs
│   │   ├── Valoraciones/ValoracionesController.cs
│   │   └── Vehiculo/VehiculoController.cs, MarcaController.cs, ConcesionarioController.cs, FotosController.cs
│   │
│   ├── 🗂 Data/                               # Contextos de BD y datos semilla
│   │   ├── Context/AppDbContextUsuarios.cs    # PostgreSQL BD 'alquiler'
│   │   ├── Context/PostgreDbContext.cs        # PostgreSQL BD 'catalogo'
│   │   ├── Context/MongoDbContext.cs          # MongoDB 'marcas'
│   │   └── Seed/                              # VehiculoSeeder, MarcaSeeder, PolizaSeeder, FotoSeeder...
│   │
│   ├── 🗂 Dto/                                # Contratos de entrada/salida y plantillas Email
│   ├── 🗂 Enums/                              # EstadoVehiculo, EstadoReserva, CategoriaVehiculo, RolUsuario...
│   ├── 🗂 Errors/                             # Jerarquía DomainError y mapeo RFC 7807
│   ├── 🗂 Generators/                         # YouTubeIdValueGenerator (ID corto 11 caracteres)
│   ├── 🗂 Hubs/                               # NotificacionesHub (SignalR en tiempo real)
│   ├── 🗂 Infrastructure/                     # Extensiones DI, Swagger/Scalar, CORS, Auth, Cassandra
│   ├── 🗂 Mappers/                            # Conversiones explícitas Entidad <-> DTO
│   ├── 🗂 Models/                             # Entidades relacionales y documentales
│   ├── 🗂 Repositories/                       # Acceso a datos (EF Core, MongoDB, Cassandra)
│   ├── 🗂 Services/                           # Lógica de negocio, TallerTransactions, Cifrado AES, Storage
│   ├── 🗂 Validators/                         # DNI, NIE, Pasaporte MRZ, Matrícula, ACRISS, Luhn
│   └── 🗂 Workers/                            # ReservaCaducidadWorker, EmailBackgroundWorker, EstadisticasWorker
│
├── 📁 clients/                                # Cliente ligero SignalR (HTML + JS)
│   └── index.html                             # Panel de notificaciones en tiempo real (@microsoft/signalr)
│
├── 📁 Alquiler-Vehiculos.Tests/               # Pruebas Unitarias e Integración (NUnit)
│   ├── Unit/                                  # Validadores, cálculo tarifas, servicios con Moq
│   └── Integration/                           # Testcontainers (PG, Mongo, Redis, Cassandra) + Concurrencia
│
├── 📁 Alquiler-Vehiculos.Storage.Tests/       # Pruebas aisladas de Storage en contenedor Linux
│
├── 📁 Alquiler-Vehiculos.Tests.E2E/           # Colecciones Bruno CLI y scripts de ejecución
│   ├── Bruno-Cli/                             # Colecciones .bru por caso de uso
│   └── scripts/bruno-e2e.ps1                  # Automatización de pruebas E2E
│
└── 📁 docs/                                   # Documentación técnica, diagramas y memorias
```

---

## 🚀 Instalación y Ejecución

### Dónde ejecutar los comandos

Abre **Docker Desktop** y después la **terminal de Rider** (PowerShell), situada en la **raíz del repositorio**: la carpeta que contiene este `README.md`, `compose.yaml`, `docker-compose.prod.yml` y `.env.example`.

**No ejecutes estos comandos desde `docs` ni desde `Alquiler-Vehiculos.Back`.** Todos los comandos Docker de los apartados siguientes se ejecutan desde la raíz.

Los dos modos arrancan la API y sus dependencias en Docker:

| Modo | Archivo Compose | Entorno de la API | URL predeterminada |
| :--- | :--- | :--- | :--- |
| Desarrollo | `compose.yaml` | `Development` | `http://localhost:8080` |
| Producción | `docker-compose.prod.yml` | `Production` | `http://localhost:5000` |

Los puertos pueden cambiar mediante `API_PORT` en `.env`. Para una demostración en desarrollo, utiliza únicamente el primer modo.

### Docker Compose — Desarrollo (Recomendado)

El sistema completo arranca con un único comando (`RNF-05`), levantando las 4 bases de datos y la **API REST**. El correo se envía **de verdad en todos los entornos** a través de un servidor SMTP real: define la variable `EMAIL_PASSWORD` (contraseña de la cuenta) antes de levantar el stack; Mailpit solo se usa en las pruebas automatizadas.

**1. Preparar la configuración (solo la primera vez, si todavía no existe `.env`):**

```powershell
Copy-Item .env.example .env
notepad .env
```

Rellena `EMAIL_PASSWORD` y configura `JWT_KEY` y `PAGOS_ENCRYPTION_KEY` siguiendo las indicaciones de la plantilla. No sobrescribas un `.env` ya configurado ni lo subas a Git. El correo de desarrollo se redirige al buzón indicado por `EMAIL_DESTINATARIO_FORZADO`.

**2. Construir y arrancar la API y las cuatro bases de datos:**

```powershell
docker compose -f compose.yaml up -d --build
```

Espera a que las dependencias estén listas; Cassandra puede tardar en iniciar. Después abre `http://localhost:8080/swagger`.

**Servicios disponibles tras el arranque:**

| Servicio | URL / Dirección | Descripción |
| :--- | :--- | :--- |
| **API REST (Backend)** | `http://localhost:8080` *(Rider: `:5216`)* | Endpoints principales de negocio y SignalR (`/hubs/notificaciones`) |
| **Documentación API (Swagger UI)** | `http://localhost:8080/swagger` | Explorador interactivo OpenAPI con autenticación JWT |
| **Cliente SignalR (HTML + JS)** | `clients/index.html` | Abrir directamente en el navegador para ver alertas en vivo |
| **Correo saliente (SMTP real)** | `smtp.gmail.com:587` | Los avisos se envían de verdad; en desarrollo llegan al buzón real indicado en `Email:DestinatarioForzado` |
| **PostgreSQL 17** | `localhost:5433` *(interno `:5432`)* | Bases de datos `alquiler` y `catalogo` |
| **MongoDB 8.0** | `localhost:27017` | Base de datos documental de marcas y modelos |
| **Redis 7.4** | `localhost:6379` | Caché distribuida LRU |
| **Apache Cassandra 5.0** | `localhost:9042` | Keyspace `alquiler_vehiculos` |

**Comandos útiles de gestión:**
```powershell
# Ver el estado de los servicios
docker compose -f compose.yaml ps

# Ver logs en tiempo real de la API
docker compose -f compose.yaml logs -f api

# Detener servicios conservando volúmenes
docker compose -f compose.yaml down
```

`Ctrl+C` sale del seguimiento de logs; no detiene los contenedores. **No añadas `-v` a `down` si quieres conservar los datos:** esa opción elimina los volúmenes del entorno.

---

### Despliegue en Producción

El archivo `docker-compose.prod.yml` arranca la API con `ASPNETCORE_ENVIRONMENT=Production` y sus cuatro motores de datos. Para construir la imagen utiliza `Alquiler-Vehiculos/Alquiler-Vehiculos.Back/Dockerfile` desde la raíz del repositorio.

**1. Preparar el `.env` de producción:**

Utiliza `.env.prod.example` como plantilla. **Si ya tienes un `.env` de desarrollo, guarda antes su configuración y no lo sobrescribas directamente.** Preferiblemente prepara producción en una carpeta de despliegue separada que contenga los archivos del proyecto.

Solo si todavía no existe `.env` en esa carpeta:

```powershell
Copy-Item .env.prod.example .env
notepad .env
```

Sustituye los valores de ejemplo de `POSTGRES_PASSWORD`, `MONGO_ROOT_PASSWORD`, `JWT_KEY` y `PAGOS_ENCRYPTION_KEY`. Configura también el correo SMTP (`EMAIL_HOST`, `EMAIL_PORT`, `EMAIL_SECURITY`, `EMAIL_USERNAME`, `EMAIL_PASSWORD` y `EMAIL_FROM`), `DOMAIN` y `CORS_ALLOWED_ORIGIN` para tu entorno. No copies el destinatario forzado de desarrollo al entorno real de producción. **Nunca subas `.env` a Git.**

**2. Construir localmente y arrancar todo el entorno:**

```powershell
docker compose -f docker-compose.prod.yml up -d --build
```

La API estará disponible por defecto en `http://localhost:5000` (o en el puerto definido por `API_PORT`).

**3. Consultar el estado, seguir los logs o detener conservando datos:**

```powershell
docker compose -f docker-compose.prod.yml ps
docker compose -f docker-compose.prod.yml logs -f api
docker compose -f docker-compose.prod.yml down
```

**Importante:** arrancar en `Production` no publica automáticamente la API en Internet ni configura HTTPS. Este Compose contiene etiquetas para Traefik, pero no incluye un servicio Traefik; el dominio y TLS necesitan infraestructura adicional. No se debe presentar este arranque por HTTP como un despliegue público completo.

**Verificación de despliegue (Health & Smoke Checks):**
- `GET /health` $\rightarrow$ `200 OK`
- `GET /api/vehiculos/disponibilidad` $\rightarrow$ `200 OK` (catálogo público disponible)
- `POST /api/reservas` (sin token) $\rightarrow$ `401 Unauthorized`

---

### Ejecución Local

1. Levantar únicamente la infraestructura en Docker:
   ```bash
   docker compose up -d postgres mongodb redis cassandra
   ```
2. Ejecutar el proyecto backend con .NET 10 SDK:
   ```bash
   cd Alquiler-Vehiculos/Alquiler-Vehiculos.Back
   dotnet restore
   dotnet run
   ```
   El envío de correo es real también en local: la contraseña de la cuenta va en
   *user-secrets* (`Email:Password`), nunca en el repositorio.

---

### Variables de Entorno

> ⚠️ **Seguridad (`RNF-03`):** Ningún secreto real ni clave de cifrado de tarjetas se almacena en el repositorio.

| Variable | Descripción | Ejemplo |
| :--- | :--- | :--- |
| `ASPNETCORE_ENVIRONMENT` | Entorno de ejecución | `Development` / `Production` |
| `ConnectionStrings__AlquilerConnection` | Cadena PostgreSQL BD transaccional | `Host=postgres;Database=alquiler;...` |
| `ConnectionStrings__CatalogoConnection` | Cadena PostgreSQL BD catálogo/taller | `Host=postgres;Database=catalogo;...` |
| `ConnectionStrings__MongoDb` | Conexión MongoDB marcas | `mongodb://mongodb:27017` |
| `ConnectionStrings__Redis` | Conexión Redis caché | `redis:6379` |
| `Cassandra__ContactPoints` | Nodo(s) Apache Cassandra | `cassandra` |
| `JwtSettings__SecretKey` | Clave firma JWT (mín. 32 caracteres) | `ClaveSecretaProduccionSuperSegura2026!` |
| `EncryptionSettings__CardKey` | Clave AES-256 (Base64 32 bytes) tarjetas | `4f8a9c2e1b7d...` |
| `Email__Host` / `Email__Port` | Servidor SMTP real (todos los entornos) | `smtp.gmail.com` / `587` |
| `Email__Username` / `Email__From` | Cuenta SMTP autenticada y remitente | `cuenta@gmail.com` |
| `Email__Password` | Contraseña SMTP (nunca en el repositorio) | *(secreto)* |
| `Email__DestinatarioForzado` | Redirige los avisos a un buzón real (solo desarrollo) | `cuenta@gmail.com` |
| `StorageSettings__BasePath` | Ruta persistente de imágenes | `wwwroot/uploads` |

---

## 🧪 Testing y Trazabilidad de Requisitos

### Pruebas Unitarias e Integración (NUnit + Testcontainers)

Requiere tener **Docker en ejecución** para que **Testcontainers** levante automáticamente los contenedores reales de PostgreSQL, MongoDB, Redis y Cassandra:

```bash
# Ejecutar toda la suite principal (Unitarias + Integración)
dotnet test Alquiler-Vehiculos/Alquiler-Vehiculos.Tests/Alquiler-Vehiculos.Tests.csproj --configuration Release

# Ejecutar con recolección de cobertura de código
dotnet test Alquiler-Vehiculos/Alquiler-Vehiculos.Tests/Alquiler-Vehiculos.Tests.csproj --collect:"XPlat Code Coverage"
```

**Resumen de ejecución verificada:**
```text
+--------------------------------------------------+
|         NUnit & Testcontainers Results           |
+--------------------------------------------------+
| Total:    142 tests                              |
| Passed:   142 tests (OK: 142)                    |
| Failed:   0 tests   (Error: 0)                   |
| Skipped:  0 tests                                |
+--------------------------------------------------+
```

---

### Pruebas de Almacenamiento (Storage Tests)

Las pruebas de subida, validación de *magic bytes*, borrado lógico histórico y limpieza de archivos se ejecutan en un proyecto aislado para garantizar paridad exacta de permisos con contenedores Linux:

```bash
dotnet test Alquiler-Vehiculos/Alquiler-Vehiculos.Storage.Tests/Alquiler-Vehiculos.Storage.Tests.csproj --configuration Release
```

---

### Pruebas End-to-End (Bruno CLI)

La colección de pruebas E2E recorre los casos de uso completos (registro, login por perfil, búsqueda de disponibilidad, reserva por categoría y matrícula, pago Luhn, recogida, devolución, taller y estadísticas):

```bash
# Instalar Bruno CLI si no está instalado
npm install -g @usebruno/cli

# Ejecutar el script automatizado de pruebas E2E
pwsh ./Alquiler-Vehiculos/Alquiler-Vehiculos.Tests.E2E/scripts/bruno-e2e.ps1
```

---

### Matriz de Trazabilidad (RF / RI / RNF / CU)

| Requisito / Caso de Uso | Descripción | Clase / Test que lo cubre |
| :--- | :--- | :--- |
| **RF-01 a RF-06** | Alta/baja flota, matrícula `1234BCD`, ACRISS, estados y búsqueda agrupada | `AcrissValidatorTests`, `MatriculaValidatorTests`, `VehiculoIntegrationTests` |
| **RF-07 y RF-08** | Partes de taller por mecánico y bloqueo con reservas vivas (`409`) | `ParteTallerIntegrationTests`, `TallerConReservasTests` |
| **RF-11 a RF-15** | Oficina única, horario estricto, relevo responsable y recargo joven (`+25 %`) | `OficinaHorarioTests`, `ClienteEdadRecargoTests`, `RelevoResponsableTests` |
| **RF-16 a RF-20** | Validadores DNI (`12345678Z`), NIE, Pasaporte MRZ (`800101`$\rightarrow$`4`) y fechas | `DocumentosValidatorTests` |
| **RF-21 a RF-25** | Pago tarjeta crédito (Luhn `79927398713`), cifrado AES-256 y cálculo de líneas | `LuhnValidatorTests`, `PagosIntegrationTests`, `CalculoLineasTests` |
| **RF-26 a RF-33** | Concurrencia simultánea (`RF-30`), máquina de estados y valoraciones | `ConcurrenciaReservasIntegrationTests`, `MaquinaEstadosTests` |
| **RF-34 a RF-40** | Correo Outbox resiliente, SignalR Hub y workers deterministas | `EmailOutboxRetryTests`, `SignalRHubAuthTests`, `CaducidadWorkerTests` |
| **RF-43 a RF-45** | Estadísticas precalculadas e idempotentes en Apache Cassandra | `CassandraEstadisticasIntegrationTests` |
| **RF-46 y RF-48** | Matriz de permisos de 5 perfiles (`401`/`403`) y gestión física de fotos | `PermisosMatrizIntegrationTests`, `Alquiler-Vehiculos.Storage.Tests` |
| **CU-01 a CU-26** | Flujos habituales y situaciones especiales (incluyendo `CU-10`, `CU-12`, `CU-15`, `CU-16`, `CU-17`, `CU-23`) | Suite de Integración + Colección Bruno E2E |

---

## 📡 API REST y Perfiles

### Resumen de Endpoints Principales

| Método | Ruta | Descripción | Perfil Autorizado |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/auth/register` · `/login` | Registro de cliente y autenticación JWT | 🌐 Público |
| `GET` | `/api/vehiculos` · `/disponibilidad` | Consulta unitaria y búsqueda agrupada por fechas | 🌐 Público (libres) / 🏢 Staff |
| `POST/PUT/DELETE` | `/api/vehiculos` | Alta, edición y baja lógica sincronizada (`Retirado`) | 👑 Administrador |
| `GET/POST/DELETE` | `/api/vehiculos/{id}/fotos` | Consulta pública y subida/borrado lógico de fotos | 🌐 GET / 👑 POST-DEL |
| `GET` | `/api/oficina` | Datos y horario semanal de la oficina de Leganés | 🌐 Público |
| `PATCH` | `/api/oficina/responsable` | Relevo del responsable activo de la oficina | 🎖 Responsable / 👑 Admin |
| `POST` | `/api/reservas` | Crear reserva por matrícula o por categoría | 👤 Cliente / 🏢 Staff / 👑 Admin |
| `PUT` | `/api/reservas/{id}/fechas` | Modificar fechas en `Pendiente` o `Confirmada` | 👤 Cliente / 🏢 Staff / 👑 Admin |
| `POST` | `/api/reservas/{id}/pagar` | Cobro con tarjeta de crédito (Luhn + AES-256) | 👤 Cliente / 🏢 Staff / 👑 Admin |
| `PATCH` | `/api/reservas/{id}/recoger` · `devolver` | Entrega y recepción del vehículo en oficina | 🏢 Trabajador / 🎖 Resp / 👑 Admin |
| `PATCH` | `/api/reservas/{id}/cancelar` · `no-presentado` | Cancelación (con reembolso) o penalización `NoPresentado` | 👤 Cliente (cancel) / 🏢 Staff |
| `POST/PATCH` | `/api/taller/partes` · `/{id}/cerrar` | Apertura y cierre de partes de mantenimiento | 🔧 Trabajador (Mecánico) / 👑 Admin |
| `POST` | `/api/valoraciones` | Valorar vehículo tras reserva `Finalizada` | 👤 Cliente (propietario) |
| `GET` | `/api/estadisticas/*` | Consultas precalculadas en Cassandra | 🎖 Responsable / 👑 Admin |

---

## 🔄 Flujo GitFlow y Panel Kanban

El proyecto sigue la metodología **GitFlow** (`RNF-06`) con las siguientes ramas y convenciones:

- **`main`:** Código estable listo para producción y etiquetado por entregas.
- **`develop`:** Rama de integración continua donde convergen las funcionalidades probadas.
- **`feature/*`:** Ramas de desarrollo incremental por módulo.

**Ejemplo de fusión documentada (`develop` $\leftarrow$ `feature/taller-transacciones`):**
- Pull Request revisado tras implementar `TallerTransactionsService` para garantizar que ningún vehículo entre en `Mantenimiento` con reservas vivas sin resolver (`RF-07`) y tras validar en verde `ParteTallerIntegrationTests`.

**Panel Kanban del Proyecto:**
- Enlace al tablero: [Tablero Kanban — Alquiler de Vehículos (Trello)](https://trello.com/b/n3tSuns6)

---

## 👥 Equipo

| Integrante | GitHub |
| :--- | :--- |
| **Antoine Lopez (Jefe de Proyecto)** | https://github.com/Antukiller |
| **Cristian Álvarez** | https://github.com/Cristian-1990 |
| **Lucía Fuertes** | https://github.com/lucia027 |
| **Adrián García-Heras** | https://github.com/AdriKael |
| **Diego González** | https://github.com/ByDiegox78 |
| **Álvaro Ruiz** | https://github.com/Phoenix2332 |
| **Laura Santamaría** | https://github.com/LSPlaura | 

---

<div align="center">

### ⭐️ ¡Gracias por revisar nuestro proyecto!

*Desarrollado con ❤️ por el equipo de 2.º DAW (IES Luis Vives) usando .NET 10, PostgreSQL, MongoDB, Redis, Cassandra y Docker*

</div>
