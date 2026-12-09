# Colección de Bruno para la presentación

Historia: **Alex y sus amigos van a la final**.

## Cómo usarla

1. Arranca la API en Development, con la semilla cargada (`docker compose up -d` y `dotnet run`).
2. En Bruno: *Open Collection* y elige esta carpeta. Selecciona el entorno **local**.
3. Comprueba que `baseUrl` en `environments/local.bru` coincide con el puerto de tu API.
4. Abre el **Runner** y lanza la colección entera. Después abre cada petición para enseñar la respuesta y la pestaña **Docs**.

## Carpetas

| Carpeta | Qué enseña |
|---|---|
| 0 - SESIONES | Login del trabajador y del mecánico de la semilla |
| 1 - ALEX Y LA FINAL | La historia completa, todo en verde: busca, se registra, reserva con seguro, extra y recargo joven, paga, recoge, devuelve, valora y revisa la trazabilidad |
| 3 - ERRORES | 401, 403, 409, 400 y 422 en los sitios que pide el enunciado |

## Dependencias de la semilla

- El Grand Scénic (`8901KLM`, categoría `Monovolumen`). Si cambiáis la semilla, cambiad `matriculaAlex` y `categoriaAlex` en el entorno.
- Los usuarios trabajador y mecánico, con las contraseñas del entorno.
- Pólizas con una básica a 0 €/día y al menos una de pago; al menos un extra activo.

Cada ejecución crea clientes nuevos y fechas al azar, así que el Runner se puede repetir.
