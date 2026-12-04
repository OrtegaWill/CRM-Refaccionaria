using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Idempotencia;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 14 (IT-075): el filtro de idempotencia no deja el cuerpo en un archivo temporal. La contraseña de la llave del sello llega en un <c>multipart</c> junto a los
/// archivos, y lo que pasa de 30 KB se escribía a disco en claro. El cuerpo entra como lo entrega el servidor: un flujo que solo se lee hacia adelante.
/// </summary>
public sealed class CuerpoEnMemoriaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "frase-inventada-grande-5821";

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_un_multipart_grande_se_queda_en_memoria_y_la_operacion_lo_lee_completo()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: false);
        var cuerpo = Multipart(100_000);
        string? tipoDeCuerpo = null;
        string? leida = null;
        long? archivo = null;

        var (estado, restaurado) = await InvocarAsync(f, cuerpo, async contexto =>
        {
            tipoDeCuerpo = contexto.Request.Body.GetType().FullName;
            var forma = await contexto.Request.ReadFormAsync();
            leida = forma["contrasena"].ToString();
            archivo = forma.Files.GetFile("cer")?.Length;
        });

        Assert.Equal("System.IO.MemoryStream", tipoDeCuerpo);
        Assert.Equal((200, Contrasena, 100_000L), (estado, leida, archivo!.Value));
        Assert.True(restaurado);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_un_cuerpo_mayor_al_tope_responde_413_sin_ejecutar_y_sin_leerlo_entero()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: false);
        var cuerpo = Multipart(3_000_000);
        var ejecutada = false;

        var (estado, _) = await InvocarAsync(f, cuerpo, _ =>
        {
            ejecutada = true;
            return Task.CompletedTask;
        });

        Assert.Equal(413, estado);
        Assert.False(ejecutada);
        Assert.InRange(cuerpo.Position, 1, 1_100_000);
        Assert.Equal(0, await f.E.ContarAsync("core_idempotencia"));
    }

    private static MemoryStream Multipart(int tamanoDelArchivo) => new(Encoding.ASCII.GetBytes(
        "--corte\r\nContent-Disposition: form-data; name=\"cer\"; filename=\"inventado.cer\"\r\n\r\n" + new string('x', tamanoDelArchivo)
        + "\r\n--corte\r\nContent-Disposition: form-data; name=\"contrasena\"\r\n\r\n" + Contrasena + "\r\n--corte--\r\n"));

    private static async Task<(int Estado, bool Restaurado)> InvocarAsync(EscenarioFiscal f, MemoryStream cuerpo, RequestDelegate operacion)
    {
        var usuario = Guid.Parse(await f.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario LIMIT 1"));
        var sesion = new SesionActual(Guid.NewGuid(), usuario, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false);
        return await f.E.EnOperacionAsync(async servicios =>
        {
            using var respuesta = new MemoryStream();
            using var entrada = new SoloHaciaAdelante(cuerpo);
            var contexto = new DefaultHttpContext { RequestServices = servicios };
            contexto.Request.Method = HttpMethods.Post;
            contexto.Request.Path = "/prueba/cuerpo-grande";
            contexto.Request.ContentType = "multipart/form-data; boundary=corte";
            contexto.Request.ContentLength = cuerpo.Length;
            contexto.Request.Headers["Idempotency-Key"] = "clave-de-cuerpo-grande";
            contexto.Request.Body = entrada;
            contexto.Response.Body = respuesta;
            contexto.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new MetadatoIdempotente()), "prueba"));

            await new IdempotenciaMiddleware(operacion).InvokeAsync(
                contexto, servicios.GetRequiredService<IConexionOperacion>(), servicios.GetRequiredService<ComandosSql>(), new Sesion(sesion),
                servicios.GetRequiredService<IReloj>(), servicios.GetRequiredService<IGeneradorIdentificador>());

            return (contexto.Response.StatusCode, ReferenceEquals(contexto.Request.Body, entrada));
        });
    }

    private sealed record Sesion(SesionActual? Actual) : IContextoOperacion
    {
        SesionActual? IContextoOperacion.Sesion => Actual;
    }

    private sealed class SoloHaciaAdelante(Stream origen) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => origen.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => origen.ReadAsync(buffer, cancellationToken);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
