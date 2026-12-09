using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>
/// La marca de la instalación (IT-489, DEC-257 y DEC-258) en <c>core_instalacion_marca</c>: tabla global sin empresa, porque describe la base. Cada cambio deja una
/// fila de bitácora (acción <c>marca_instalacion</c>, sin usuario: lo corre el instalador) con el valor anterior y el nuevo.
/// </summary>
public sealed class ServicioDeMarcaDeInstalacion(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores) : IMarcaDeInstalacion
{
    // Identificador fijo de la «entidad» instalación en la bitácora (la bitácora exige uno; la marca no tiene id propio).
    private static readonly Guid EntidadInstalacion = new("00000000-0000-7000-8000-0000000000a1");

    private static readonly string[] Tipos = [ValoresDeMarca.Productiva, ValoresDeMarca.Demo];
    private static readonly string[] EstadosDeCatalogos = [ValoresDeMarca.NoSolicitados, ValoresDeMarca.Cargados, ValoresDeMarca.Pendientes];

    public async Task<MarcaDeInstalacion> LeerAsync(CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync("SELECT clave, valor FROM core_instalacion_marca", l => (Clave: l.GetString(0), Valor: l.GetString(1)), cancelacion);
        return new MarcaDeInstalacion(
            filas.FirstOrDefault(f => f.Clave == ValoresDeMarca.ClaveTipo).Valor ?? ValoresDeMarca.Productiva,
            filas.FirstOrDefault(f => f.Clave == ValoresDeMarca.ClaveCatalogos).Valor ?? ValoresDeMarca.NoSolicitados);
    }

    public Task<Resultado<bool>> FijarAsync(string? tipo, string? catalogos, CancellationToken cancelacion)
    {
        var errores = new List<DetalleError>();
        if (tipo is not null && !Tipos.Contains(tipo))
        {
            errores.Add(new DetalleError("tipo", "El tipo debe ser productiva o demo."));
        }

        if (catalogos is not null && !EstadosDeCatalogos.Contains(catalogos))
        {
            errores.Add(new DetalleError("catalogos", "Los catálogos deben ser no_solicitados, cargados o pendientes."));
        }

        if (errores.Count > 0)
        {
            return Task.FromResult(Resultado.Fallo<bool>(ErroresCore.DatosInvalidos(errores)));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var cambio = false;
                if (tipo is not null)
                {
                    cambio |= await FijarClaveAsync(ValoresDeMarca.ClaveTipo, tipo, null, ct);
                }

                if (catalogos is not null)
                {
                    cambio |= await FijarClaveAsync(ValoresDeMarca.ClaveCatalogos, catalogos, null, ct);
                }

                return Resultado.Correcto(cambio);
            },
            cancelacion);
    }

    public Task<bool> CatalogosCargadosAsync(CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await FijarClaveAsync(ValoresDeMarca.ClaveCatalogos, ValoresDeMarca.Cargados, ValoresDeMarca.Pendientes, ct)),
            cancelacion).ContinueWith(t => t.Result.Valor, TaskScheduler.Default);

    // Dentro de la transacción. «soloSiEs»: solo cambia si el valor actual es ese. Escribe solo si el valor es distinto; sin fila, siempre inserta.
    private async Task<bool> FijarClaveAsync(string clave, string valor, string? soloSiEs, CancellationToken ct)
    {
        var actual = await sql.EscalarAsync("SELECT valor FROM core_instalacion_marca WHERE clave = @c FOR UPDATE", ct, ("@c", clave)) as string;
        if ((soloSiEs is not null && actual != soloSiEs) || actual == valor)
        {
            return false;
        }

        var ahora = reloj.Ahora;
        if (actual is null)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_instalacion_marca (clave, valor, version, actualizado_en) VALUES (@c, @v, 1, @a)", ct, ("@c", clave), ("@v", valor), ("@a", ahora));
        }
        else
        {
            _ = await sql.EjecutarAsync(
                "UPDATE core_instalacion_marca SET valor = @v, version = version + 1, actualizado_en = @a WHERE clave = @c", ct, ("@c", clave), ("@v", valor), ("@a", ahora));
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO core_bitacora (id, entidad, entidad_id, accion, valores_anteriores, valores_nuevos, correlacion, creado_en) "
            + "VALUES (@id, 'instalacion', @eid, 'marca_instalacion', CAST(@ant AS JSON), CAST(@nue AS JSON), 'marca-instalacion', @a)", ct,
            ("@id", identificadores.Nuevo()), ("@eid", EntidadInstalacion),
            ("@ant", actual is null ? null : JsonSerializer.Serialize(new Dictionary<string, string> { [clave] = actual })),
            ("@nue", JsonSerializer.Serialize(new Dictionary<string, string> { [clave] = valor })), ("@a", ahora));
        return true;
    }
}
