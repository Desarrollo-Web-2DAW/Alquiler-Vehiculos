# Bitácora — Pareja Laura y Lucía


## Decisión 1 - RF-02: Matrícula

Se comprueba en el validador del servicio.

---

## Decisión 2 - RF-03: ACRISS

Entendiéndolo de la siguiente manera: un ACRISS sirve para poder entregar al cliente un vehículo de una categoría similar en el caso de que este, por algún problema, falle una vez es alquilado o está reservado. Además, el ACRISS no es un código que el cliente entienda, sino que sirve para que el administrador, responsable y trabajadores tengan más conocimiento sobre el tipo de coche que es.

Dentro del sistema se ha tratado a cada posición de la letra del ACRISS como una enum, cada enum guarda las letras disponibles para esa posición relacionadas con sus significados, dejando así el campo del código completo como un campo calculado en base a cada enum seleccionada.
Para facilitar la creación de un vehículo, como lo hace el administrador, se utiliza el campo del ACRISS, se comprueba con el validador que el ACRISS sea uno correcto y en el mapeador se intenta obtener de él la carrocería (de la 2.ª letra, el tipo), el combustible y el tipo de transmisión. De esta manera, el ACRISS funciona como una fuente de la verdad y es menos propenso a datos incongruentes en el mismo modelo. Las dos excepciones en cuanto a carrocería son Hatchback, que se utiliza el número de puertas para saber si es un hatchback o no, y que cuando sea Berlina, la oficina no trabaja con ese tipo de carrocería, por lo que se traduce a Sedan.

---

## Decisión 3 - RF-06: Consultas de la flota

Se hace mediante una query, para ello hemos creado un DTO de con los campos por los que desea filtrar el usuario en ese momento, y otro DTO con el recuento ya hecho con los datos que el enunciado pide sacar por cada consulta, de esta forma se le lanza la consulta directamente a la BBDD en el repositorio y se genera el DTO de salida desde el service.

---

## Decisión 4 - RF-09: Marcas y modelos

Utilizando Mongo como base de datos para embeber modelos dentro de la entidad de marca y que no sea una entidad como tal, fácil solución a la relación que se daba en SQL N:N de marcas a modelos (una marca tiene muchos modelos y un modelo puede pertenecer a muchas marcas).

---


## Decisión 5 - RF-48: Almacenamiento de ficheros

Se ha intentado hacer mediante un storage desacoplado, de manera que, aunque ahora se utilice para almacenar vehículos, en un futuro se puede utilizar para más cosas. Se ha dividido en validador, servicio lógico, servicio físico (toca los ficheros) y el repositorio de la base de datos.

El validador comprueba extensión, MIME, que no sea nulo. Lo que se hace es que, en el caso de que una operación falle, siempre se borre de la base de datos, ya que, si no, el usuario volvería a subir otra foto, esta foto quedaría con un ID nuevo y habría tanto archivos huérfanos como modelos abandonados. El orden de prioridad es: primero se comprueba que el método principal se puede hacer; si no, se borra de la base de datos el modelo de foto y ya el archivo. El archivo como último, ya que es más fácil borrarlos a mano mediante logs o servicios automáticos background que ensuciar la base de datos.

---

## Decisión 6 - Servicios, caché, repositorios y autorización

Servicio que implementa el Cache Aside, repositorios, autorización de los endpoints según los requisitos del usuario. También se usan validadores con FluentValidation para ser más específicos en la validación.

---

## Decisión 7 - PostgreSQL y MongoDB

La mayoría de modelos están en Postgres para asegurar la integridad referencial y la consistencia de los datos, además de que facilita transacciones siguiendo los principios ACID.

Por otro lado, MongoDB se eligió para marcas por su flexibilidad, lo importante no son los modelos que haya ni a qué marcas esté asociado, sino que se guarde la información y se permita extraerla para asociarla con un vehículo. Por lo tanto, se podía guardar marca con modelo embebido y vehículo en Postgres con campos simples para marca y modelo.

---