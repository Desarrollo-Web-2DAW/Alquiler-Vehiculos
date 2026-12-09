namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>
///     Configuración del servicio de correo (sección <c>Email</c> de la configuración).
///     El envío es real en todos los entornos (requisito de entrega): SMTP de la
///     cuenta del proyecto con TLS y credenciales fuera del repositorio (RNF-03).
/// </summary>
public class EmailSettings {
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string Seccion = "Email";

    /// <summary>Servidor SMTP real (por ejemplo, smtp.gmail.com).</summary>
    public string Host { get; set; } = "localhost";

    /// <summary>Puerto SMTP (587 con STARTTLS).</summary>
    public int Port { get; set; } = 1025;

    /// <summary>Usuario SMTP (cuenta del proyecto).</summary>
    public string? Username { get; set; }

    /// <summary>Contraseña SMTP (nunca en el repositorio; user-secrets en desarrollo y variable de entorno en producción).</summary>
    public string? Password { get; set; }

    /// <summary>Correo del remitente (la cuenta SMTP autenticada).</summary>
    public string From { get; set; } = "no-reply@alquilervehiculos.local";

    /// <summary>Nombre visible del remitente.</summary>
    public string FromName { get; set; } = "Alquiler Vehículos";

    /// <summary>Seguridad de la conexión: <c>None</c>, <c>Auto</c>, <c>Ssl</c> o <c>Tls</c>.</summary>
    public string Security { get; set; } = "None";

    /// <summary>
    ///     <c>true</c> envía de verdad por SMTP; <c>false</c> usa el servicio
    ///     simulado en memoria (solo para pruebas automatizadas).
    /// </summary>
    public bool UseSmtp { get; set; } = true;

    /// <summary>
    ///     Si está definido, todos los correos se envían a esta dirección en lugar
    ///     del destinatario original. Útil en desarrollo para que los avisos lleguen
    ///     a un buzón real mientras los datos semilla usen direcciones no registradas.
    ///     En producción no se define: cada cliente recibe el correo en su dirección.
    /// </summary>
    public string? DestinatarioForzado { get; set; }

    /// <summary>Máximo de intentos de envío antes de marcar el correo como fallido.</summary>
    public int MaxIntentos { get; set; } = 5;

    /// <summary>Segundos base del backoff exponencial de reintentos (30, 60, 120...).</summary>
    public int IntervaloBaseReintentosSegundos { get; set; } = 30;

    /// <summary>Segundos entre pasadas del worker sobre la cola de envío.</summary>
    public int FrecuenciaProcesoSegundos { get; set; } = 10;

    /// <summary>Número máximo de correos procesados por pasada del worker.</summary>
    public int LoteMaximo { get; set; } = 20;
}
