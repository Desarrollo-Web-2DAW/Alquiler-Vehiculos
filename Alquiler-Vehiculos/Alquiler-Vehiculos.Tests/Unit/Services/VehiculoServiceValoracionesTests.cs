using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Vehiculo;
using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Models.Valoraciones;
using Alquiler_Vehiculos.Models.Vehiculo;
using FluentAssertions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services;

/// <summary>
/// Tests de <see cref="Alquiler_Vehiculos.Services.Vehiculo.VehiculoService"/> centrados en las
/// valoraciones que se añaden a cada vehículo en GetAll, GetPaged, GetById y GetByMatricula.
/// </summary>
public partial class VehiculoServiceTests
{
    private const string OtroVehiculoId = "veh-2";
    private static readonly DateTime FechaValoracion = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    private static Valoracion CrearValoracion(string vehiculoId, int puntuacion, string texto, int dias = 0) => new()
    {
        Id = Guid.NewGuid(),
        ReservaId = Guid.NewGuid(),
        ClienteId = Guid.NewGuid(),
        VehiculoId = vehiculoId,
        Puntuacion = puntuacion,
        Texto = texto,
        Fecha = FechaValoracion.AddDays(dias)
    };

    private static ValoracionDto ADto(Valoracion v) => new(v.Id, v.Puntuacion, v.Texto, v.Fecha);

    private void ConfigurarValoraciones(string vehiculoId, params Valoracion[] valoraciones) =>
        _valoracionesRepository.Setup(r => r.GetByVehiculoId(vehiculoId)).ReturnsAsync(valoraciones);

    // ---------------------------------------------------------------- GetAll

    [Test]
    public async Task GetAll_ConValoraciones_IncluyeEnCadaVehiculoSoloLasSuyas()
    {
        // Arrange
        var v1a = CrearValoracion(VehiculoId, 5, "Genial", dias: 2);
        var v1b = CrearValoracion(VehiculoId, 3, "Normal", dias: 1);
        var v2 = CrearValoracion(OtroVehiculoId, 1, "Malo");
        _repository.Setup(r => r.GetAll()).ReturnsAsync([
            CrearModelo(),
            CrearModelo(MatriculaNueva) with { Id = OtroVehiculoId }
        ]);
        ConfigurarValoraciones(VehiculoId, v1a, v1b);
        ConfigurarValoraciones(OtroVehiculoId, v2);

        // Act
        var resultado = (await _service.GetAll()).ToList();

        // Assert
        resultado.Should().HaveCount(2);
        resultado[0].Id.Should().Be(VehiculoId);
        resultado[0].Valoraciones.Should().Equal(ADto(v1a), ADto(v1b));
        resultado[1].Id.Should().Be(OtroVehiculoId);
        resultado[1].Valoraciones.Should().Equal(ADto(v2));
        _valoracionesRepository.Verify(r => r.GetByVehiculoId(VehiculoId), Times.Once);
        _valoracionesRepository.Verify(r => r.GetByVehiculoId(OtroVehiculoId), Times.Once);
    }

    [Test]
    public async Task GetAll_VehiculoSinValoraciones_DevuelveListaVaciaNoNula()
    {
        // Arrange
        _repository.Setup(r => r.GetAll()).ReturnsAsync([CrearModelo()]);

        // Act
        var resultado = (await _service.GetAll()).ToList();

        // Assert
        resultado.Should().ContainSingle().Which.Valoraciones.Should().NotBeNull().And.BeEmpty();
    }

    [Test]
    public async Task GetAll_SinVehiculos_NoConsultaValoraciones()
    {
        // Arrange
        _repository.Setup(r => r.GetAll()).ReturnsAsync([]);

        // Act
        await _service.GetAll();

        // Assert
        _valoracionesRepository.Verify(r => r.GetByVehiculoId(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task GetAll_ConsultaLasValoracionesDeUnaEnUna()
    {
        // Arrange: el DbContext no admite operaciones simultáneas.
        _repository.Setup(r => r.GetAll()).ReturnsAsync([
            CrearModelo(),
            CrearModelo(MatriculaNueva) with { Id = OtroVehiculoId },
            CrearModelo("9999DDD") with { Id = "veh-3" }
        ]);
        var maxConcurrentes = ConfigurarValoracionesLentas();

        // Act
        await _service.GetAll();

        // Assert
        maxConcurrentes().Should().Be(1);
    }

    // ---------------------------------------------------------------- GetPaged

    [Test]
    public async Task GetPaged_ConValoraciones_IncluyeLasDeCadaVehiculoDeLaPaginaYConservaElTotal()
    {
        // Arrange
        var v1 = CrearValoracion(VehiculoId, 4, "Bien");
        var v2 = CrearValoracion(OtroVehiculoId, 2, "Regular");
        _repository.Setup(r => r.GetPaged(1, 2)).ReturnsAsync(([
            CrearModelo(),
            CrearModelo(MatriculaNueva) with { Id = OtroVehiculoId }
        ], 5));
        ConfigurarValoraciones(VehiculoId, v1);
        ConfigurarValoraciones(OtroVehiculoId, v2);

        // Act
        var (items, total) = await _service.GetPaged(1, 2);
        var lista = items.ToList();

        // Assert
        total.Should().Be(5);
        lista.Select(v => v.Id).Should().Equal(VehiculoId, OtroVehiculoId);
        lista[0].Valoraciones.Should().Equal(ADto(v1));
        lista[1].Valoraciones.Should().Equal(ADto(v2));
    }

    [Test]
    public async Task GetPaged_PaginaVacia_NoConsultaValoraciones()
    {
        // Arrange
        _repository.Setup(r => r.GetPaged(3, 10)).ReturnsAsync((Enumerable.Empty<VehiculoModel>(), 4));

        // Act
        var (items, total) = await _service.GetPaged(3, 10);

        // Assert
        items.Should().BeEmpty();
        total.Should().Be(4);
        _valoracionesRepository.Verify(r => r.GetByVehiculoId(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task GetPaged_ConsultaLasValoracionesDeUnaEnUna()
    {
        // Arrange
        _repository.Setup(r => r.GetPaged(1, 3)).ReturnsAsync(([
            CrearModelo(),
            CrearModelo(MatriculaNueva) with { Id = OtroVehiculoId },
            CrearModelo("9999DDD") with { Id = "veh-3" }
        ], 3));
        var maxConcurrentes = ConfigurarValoracionesLentas();

        // Act
        await _service.GetPaged(1, 3);

        // Assert
        maxConcurrentes().Should().Be(1);
    }

    // ---------------------------------------------------------------- GetById / GetByMatricula

    [TestCase(false)]
    [TestCase(true)]
    public async Task GetDetalle_FueraDeCache_IncluyeValoracionesYLasGuardaEnCache(bool porMatricula)
    {
        // Arrange
        var valoracion = CrearValoracion(VehiculoId, 5, "Excelente");
        ConfigurarValoraciones(VehiculoId, valoracion);
        if (porMatricula)
            _repository.Setup(r => r.GetByMatricula(Matricula)).ReturnsAsync(CrearModelo());
        else
            _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());

        // Act
        var resultado = porMatricula
            ? await _service.GetByMatricula(Matricula)
            : await _service.GetById(VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Valoraciones.Should().Equal(ADto(valoracion));
        _valoracionesRepository.Verify(r => r.GetByVehiculoId(VehiculoId), Times.Once);
        _cache.Verify(c => c.SetAsync(ClaveVehiculo + VehiculoId,
            It.Is<VehiculoDto>(d => d.Valoraciones.Count() == 1), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.SetAsync(ClaveMatricula + Matricula,
            It.Is<VehiculoDto>(d => d.Valoraciones.Count() == 1), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GetDetalle_EnCacheConValoracionesAntiguas_LasSustituyePorLasActuales(bool porMatricula)
    {
        // Arrange
        var antigua = CrearValoracion(VehiculoId, 1, "Antigua");
        var actual = CrearValoracion(VehiculoId, 5, "Actual");
        var cacheada = CrearDto() with { Valoraciones = [ADto(antigua)] };
        var clave = porMatricula ? ClaveMatricula + Matricula : ClaveVehiculo + VehiculoId;
        _cache.Setup(c => c.GetAsync<VehiculoDto>(clave, It.IsAny<CancellationToken>())).ReturnsAsync(cacheada);
        ConfigurarValoraciones(VehiculoId, actual);

        // Act
        var resultado = porMatricula
            ? await _service.GetByMatricula(Matricula)
            : await _service.GetById(VehiculoId);

        // Assert
        resultado.Value.Valoraciones.Should().Equal(ADto(actual));
        _repository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.GetByMatricula(It.IsAny<string>()), Times.Never);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GetDetalle_FueraDeCacheSinValoraciones_DevuelveListaVacia(bool porMatricula)
    {
        // Arrange
        if (porMatricula)
            _repository.Setup(r => r.GetByMatricula(Matricula)).ReturnsAsync(CrearModelo());
        else
            _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());

        // Act
        var resultado = porMatricula
            ? await _service.GetByMatricula(Matricula)
            : await _service.GetById(VehiculoId);

        // Assert
        resultado.Value.Valoraciones.Should().NotBeNull().And.BeEmpty();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GetDetalle_VehiculoInexistente_NoConsultaValoraciones(bool porMatricula)
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);
        _repository.Setup(r => r.GetByMatricula(Matricula)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = porMatricula
            ? await _service.GetByMatricula(Matricula)
            : await _service.GetById(VehiculoId);

        // Assert
        resultado.IsFailure.Should().BeTrue();
        _valoracionesRepository.Verify(r => r.GetByVehiculoId(It.IsAny<string>()), Times.Never);
    }

    // ---------------------------------------------------------------- Helpers

    /// <summary>
    /// Hace que cada consulta de valoraciones tarde un poco y devuelve una función que
    /// informa del máximo de consultas que llegaron a estar en curso a la vez.
    /// </summary>
    private Func<int> ConfigurarValoracionesLentas()
    {
        var enCurso = 0;
        var maximo = 0;
        _valoracionesRepository
            .Setup(r => r.GetByVehiculoId(It.IsAny<string>()))
            .Returns(async () =>
            {
                var actuales = Interlocked.Increment(ref enCurso);
                InterlockedMax(ref maximo, actuales);
                await Task.Delay(20);
                Interlocked.Decrement(ref enCurso);
                return Enumerable.Empty<Valoracion>();
            });
        return () => maximo;
    }

    private static void InterlockedMax(ref int destino, int valor)
    {
        int actual;
        while (valor > (actual = Volatile.Read(ref destino)))
            if (Interlocked.CompareExchange(ref destino, valor, actual) == actual)
                return;
    }
}
