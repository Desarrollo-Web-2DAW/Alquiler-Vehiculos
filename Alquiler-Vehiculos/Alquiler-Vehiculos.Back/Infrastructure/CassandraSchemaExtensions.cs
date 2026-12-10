using Cassandra;
using ISession = Cassandra.ISession;

namespace Alquiler_Vehiculos.Infrastructure;

public static class CassandraSchemaExtensions {
    public static async Task CreateSchema(ISession session) {
        // 1. Todos los eventos, consultables por día (RF-39, RI-02, RI-05).
        // reserva_id, importe, poliza_id y nombre_poliza pueden ser null (ej. EntradaTaller / SalidaTaller).
        await session.ExecuteAsync(new SimpleStatement(@"
            CREATE TABLE IF NOT EXISTS eventos_por_dia (
                fecha_dia text,
                fecha timestamp,
                evento_id uuid,
                reserva_id text,
                vehiculo_id text,
                tipo text,
                importe decimal,
                marca text,
                modelo text,
                poliza_id text,
                nombre_poliza text,
                tipo_categoria text,
                PRIMARY KEY ((fecha_dia), fecha, evento_id)
            ) WITH CLUSTERING ORDER BY (fecha DESC, evento_id ASC);
        "));

        // 2. Historial de eventos de una reserva.
        // IMPORTANTE al insertar: solo escribir aquí si reserva_id NO es null/vacío
        // (en EntradaTaller / SalidaTaller no hay reserva y Cassandra rechaza null en la partition key).
        await session.ExecuteAsync(new SimpleStatement(@"
            CREATE TABLE IF NOT EXISTS eventos_por_reserva (
                reserva_id text,
                fecha timestamp,
                evento_id uuid,
                vehiculo_id text,
                tipo text,
                importe decimal,
                marca text,
                modelo text,
                poliza_id text,
                nombre_poliza text,
                tipo_categoria text,
                PRIMARY KEY ((reserva_id), fecha, evento_id)
            ) WITH CLUSTERING ORDER BY (fecha DESC, evento_id ASC);
        "));

        // 3. Historial de eventos de un vehículo (incluye reservas y partes de taller).
        await session.ExecuteAsync(new SimpleStatement(@"
            CREATE TABLE IF NOT EXISTS eventos_por_vehiculo (
                vehiculo_id text,
                fecha timestamp,
                evento_id uuid,
                reserva_id text,
                tipo text,
                importe decimal,
                marca text,
                modelo text,
                poliza_id text,
                nombre_poliza text,
                tipo_categoria text,
                PRIMARY KEY ((vehiculo_id), fecha, evento_id)
            ) WITH CLUSTERING ORDER BY (fecha DESC, evento_id ASC);
        "));

        // 4. Modelos más reservados
        await session.ExecuteAsync(new SimpleStatement(@"
            CREATE TABLE IF NOT EXISTS modelos_mas_reservados(
                periodo text,
                total_reservas int,
                marca text,
                modelo text,
                PRIMARY KEY((periodo), total_reservas, marca, modelo)
            ) WITH CLUSTERING ORDER BY (total_reservas DESC, marca ASC, modelo DESC);
        "));

        // 5. Poliza más contratada
        await session.ExecuteAsync(new SimpleStatement(@"
            CREATE TABLE IF NOT EXISTS poliza_mas_contratada(
                periodo text,
                total_contrataciones int,
                nombre_poliza text,
                PRIMARY KEY((periodo), total_contrataciones, nombre_poliza)
            ) WITH CLUSTERING ORDER BY (total_contrataciones DESC, nombre_poliza ASC);
        "));

        // 6. Poliza más contratada
        await session.ExecuteAsync(new SimpleStatement(@"
            CREATE TABLE IF NOT EXISTS categoria_mas_alquilada_por_mes(
                mes text,
                tipo_categoria text,
                total_alquiladas int,
                PRIMARY KEY((mes), total_alquiladas, tipo_categoria)
            ) WITH CLUSTERING ORDER BY (total_alquiladas DESC, tipo_categoria ASC);
        "));

        // 7. Ocupación de flota
        await session.ExecuteAsync(new SimpleStatement(@"
            CREATE TABLE IF NOT EXISTS ocupacion_flota(
                fecha text,
                estado text,
                total int,
                PRIMARY KEY((fecha), estado)
            ) WITH CLUSTERING ORDER BY (Estado ASC)
        "));
    }
}
