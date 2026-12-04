# Decisiones del proyecto

## Persistencia de Póliza: PostgreSQL

**Decisión:** guardar Póliza en PostgreSQL, dentro del catálogo gestionado por `Data/Context/PostgreDbContext.cs`, junto a vehículos. No pertenece a `AppDbContextUsuarios`.

### Justificación

- Las pólizas son un catálogo con tarifas diarias que se consulta al contratar una reserva.
- Se utiliza el contexto del catálogo, sin duplicar la tabla en el contexto de usuarios.
- Reserva y sus líneas se guardan en la base transaccional de usuarios. `LineaReserva.PolizaId` conserva el identificador de la póliza contratada y la reserva conserva el nombre y la tarifa fijados al crearla.

**Alternativa descartada:** guardar las pólizas en usuarios o mantener una copia en cada base. Se evita mezclar el catálogo con las cuentas y mantener dos catálogos que puedan divergir.

**Límite del diseño actual:** aunque ambas bases usan PostgreSQL, son bases distintas. No existe una clave foránea entre `LineaReserva.PolizaId` y la tabla de pólizas del catálogo. La aplicación comprueba la póliza al reservar; no se atribuye esa garantía a una FK inexistente.

## Protección de la póliza básica de 0 euros (RF-23)

**Decisión:** todas las pólizas generan su identificador con `Guid.NewGuid()` en el modelo.
El GUID solo identifica el registro: no indica si la póliza es básica y no tiene un valor fijo.
`PolizaSeeder` marca la básica con el campo booleano `EsBasica = true`.
Ese campo es interno: no se recibe en los DTO de creación o actualización.

### Regla de negocio

- La básica debe permanecer activa y con `IncrementoDiario = 0`.
- No se permite su baja lógica ni su desactivación.
- Se permite modificar su nombre y descripción, conservando el identificador, la activación y el incremento cero.
- `PolizaService` comprueba estas condiciones antes de actualizar o dar de baja.
  Si se incumplen, devuelve `POLIZA_BASICA_PROTEGIDA` (HTTP 422) sin llamar a la escritura del repositorio ni invalidar la caché.
- Las demás pólizas conservan las operaciones de modificación, desactivación y baja lógica ya definidas.


### Alcance de la protección y de la semilla

La protección se aplica a las operaciones que pasan por `PolizaService`; no es una restricción
de la base de datos frente a SQL directo.

## Inicialización de pólizas y producción (RF-23, RI-03)

**Decisión:** separar los ejemplos de desarrollo de la básica obligatoria.

- **Development:** se mantiene `EnsureDeletedAsync` para la base de usuarios antes de aplicar sus migraciones. El catálogo tiene otra inicialización: aplica migraciones sin borrarse y carga la básica y tres ejemplos mediante `SeedAsync` solo si la tabla de pólizas está vacía. Después comprueba la básica con `EnsureBasicaAsync`.
- **Producción:** no se borran datos. Tras las migraciones, `EnsureBasicaAsync` crea únicamente la básica si la tabla está vacía; no inserta ejemplos.
- Si ya existe una sola básica activa, no eliminada y de incremento cero, se conserva su GUID y todos sus datos sin duplicarla.
- Si hay datos anteriores sin básica marcada, varias básicas o una básica incoherente, se detiene la inicialización de pólizas con un aviso para revisión manual. No se elige por nombre o precio ni se reparan datos automáticamente.
- Las migraciones ya aplicadas antes de ese aviso no se deshacen.

Se adapta la separación por entornos de `11-ProductosEFCore` del profesor y el procedimiento de comprobación previa del seeder de concesionarios. La básica obligatoria también en producción es una decisión del proyecto para cubrir RF-23.

### Comprobación aislada

`PolizaSeederIntegrationTests.cs`, en `Alquiler-Vehiculos.Tests/Integration/Data/Seed/Poliza/`, aplica las migraciones reales en PostgreSQL 17 mediante Testcontainers. Comprueba creación, conservación, repetición sin duplicados y rechazo de datos ambiguos o incoherentes, con NUnit, FluentAssertions y AAA.

```powershell
dotnet test Alquiler-Vehiculos/Alquiler-Vehiculos.Tests/Alquiler-Vehiculos.Tests.csproj --no-restore --filter "FullyQualifiedName~PolizaSeederIntegrationTests"
```

Resultado del 03/12/2026: **Total: 9 · OK: 9 · KO: 0**. No utiliza la base habitual ni arranca la API. El contenedor se elimina al terminar; no es una prueba de permisos ni del arranque HTTP completo.

Este resultado es histórico: no acredita los cambios posteriores en contextos, contratos o migraciones. Por decisión de Lucia, no se vuelven a ejecutar ni ampliar los tests mientras revisa el back.

## Una única póliza contratada por reserva (RF-23, RF-25)

**Decisión:** la cobertura básica es siempre el mínimo incluido. Cada reserva tiene una sola línea de tipo `Poliza`:

- Si no se recibe `PolizaId`, se asigna la básica activa, identificada por `EsBasica`, con incremento diario cero.
- Si se recibe un identificador, se contrata esa póliza si está disponible. Su cobertura amplía e incluye la mínima: no se añade otra línea de básica de 0 euros.
- No se admite una lista de pólizas ni se acumulan varias ampliaciones en la misma reserva.
- Si la póliza indicada no existe, está eliminada o inactiva, la reserva se rechaza; no se sustituye silenciosamente por la básica.
- Si no hay básica válida cuando se solicita la opción por defecto, tampoco se inventa una póliza gratuita.

**Justificación:** Lucia aclaró esta interpretación tras hablar con el profesor: la ampliación incluye el mínimo obligatorio. Se mantiene «exactamente una póliza» de RF-23 y se evita duplicar una cobertura que ya está incluida.

**Alternativa descartada:** guardar una línea de básica más otra de ampliación. El desglose elegido refleja una única cobertura contratada, básica o ampliada.

### Importe e histórico

La línea de póliza utiliza los días del alquiler como `Cantidad`, el incremento diario como `PrecioUnitario` y su producto como `Subtotal`. El precio total suma los subtotales de todas las líneas.

La reserva conserva `NombrePolizaCongelada` e `IncrementoPolizaDiaCongelado`. Al modificar fechas se recalculan los días con esa tarifa, no con el precio actual del catálogo. Dar de baja una póliza es lógico y no borra el desglose de las reservas anteriores.

**Ejemplo:** vehículo a 50 euros/día y póliza ampliada a 7 euros/día durante 3 días, para un cliente sin recargo joven: vehículo 150 euros, póliza 21 euros, total 171 euros. Con básica: póliza 0 euros y total 150 euros. En ambos casos hay una sola línea de póliza.