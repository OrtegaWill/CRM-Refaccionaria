using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Infraestructura;

/// <summary>
/// Registro de los permisos que declaran los módulos (hueco 5 de SC-010). Idempotente: arrancar dos veces no duplica nada, y
/// nada se borra. El identificador de un permiso nuevo sale de su código, de modo que es el mismo en todas las sucursales y en la
/// base central (<c>core/0003</c>); los permisos sembrados por migración conservan el suyo.
/// </summary>
internal sealed class RegistroDePermisos(IConexionOperacion operacion, IReloj reloj) : IRegistroDePermisos
{
    private static readonly Guid EspacioDeNombres = Guid.Parse("6f1c0e5a-3d9b-4c52-9a77-2b8d0c4e91aa");

    /// <summary>Identificador estable de un permiso, derivado de su código (SHA-256, UUID versión 8).</summary>
    public static Guid IdentificadorDe(string codigo)
    {
        var entrada = EspacioDeNombres.ToByteArray(bigEndian: true).Concat(Encoding.UTF8.GetBytes(codigo)).ToArray();
        var bytes = SHA256.HashData(entrada)[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    // Se usa SQL directo y no el contexto del ORM: el registro corre al arrancar, incluso en arranques que no tocan la base, y no debe
    // crear el servicio interno del ORM antes que ninguna operación real.
    public async Task<(int Permisos, int Concesiones)> RegistrarAsync(IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(modulos);
        var declaraciones = modulos.SelectMany(m => m.Permisos.Select(p => (Modulo: m.Codigo, Permiso: p))).ToList();
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = reloj.Ahora.UtcDateTime;
                var existentes = new Dictionary<string, (Guid Id, string Descripcion, bool AdmiteLimite)>(StringComparer.Ordinal);
                await using (var lectura = Comando("SELECT id, codigo, descripcion, admite_limite FROM core_permiso"))
                await using (var lector = await lectura.ExecuteReaderAsync(ct))
                {
                    while (await lector.ReadAsync(ct))
                    {
                        existentes[lector.GetString(1)] = (lector.GetGuid(0), lector.GetString(2), lector.GetBoolean(3));
                    }
                }

                var cambiados = 0;
                foreach (var (modulo, declarado) in declaraciones)
                {
                    if (existentes.TryGetValue(declarado.Codigo, out var actual))
                    {
                        if (actual.Descripcion != declarado.Descripcion || actual.AdmiteLimite != declarado.AdmiteLimite)
                        {
                            await Ejecutar(
                                "UPDATE core_permiso SET descripcion = @d, admite_limite = @l, actualizado_en = @ahora, version = version + 1 WHERE id = @id",
                                ct, ("@d", declarado.Descripcion), ("@l", declarado.AdmiteLimite), ("@ahora", ahora), ("@id", actual.Id));
                            cambiados++;
                        }

                        continue;
                    }

                    var id = IdentificadorDe(declarado.Codigo);
                    await Ejecutar(
                        "INSERT INTO core_permiso (id, codigo, modulo, descripcion, admite_limite, creado_en) VALUES (@id, @c, @m, @d, @l, @ahora)",
                        ct, ("@id", id), ("@c", declarado.Codigo), ("@m", modulo), ("@d", declarado.Descripcion), ("@l", declarado.AdmiteLimite), ("@ahora", ahora));
                    existentes[declarado.Codigo] = (id, declarado.Descripcion, declarado.AdmiteLimite);
                    cambiados++;
                }

                var concesiones = 0;
                foreach (var (_, permiso) in declaraciones.Where(d => d.Permiso.RolesDeOrigen.Count > 0))
                {
                    foreach (var entrada in permiso.RolesDeOrigen)
                    {
                        var (nombreRol, limiteDeOrigen) = SepararLimite(entrada);
                        Guid? rolId = null;
                        await using (var busca = Comando("SELECT id FROM core_rol WHERE es_semilla = 1 AND nombre = @n", ("@n", nombreRol)))
                        {
                            if (await busca.ExecuteScalarAsync(ct) is Guid encontrado)
                            {
                                rolId = encontrado;
                            }
                        }

                        if (rolId is not { } rol)
                        {
                            continue;
                        }

                        var permisoId = existentes[permiso.Codigo].Id;
                        await using var existe = Comando("SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = @r AND permiso_id = @p", ("@r", rol), ("@p", permisoId));
                        if (Convert.ToInt64(await existe.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture) > 0)
                        {
                            continue;
                        }

                        await Ejecutar(
                            "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) VALUES (@id, @r, @p, @l, @ahora)",
                            ct, ("@id", IdentificadorDe($"{rol}|{permiso.Codigo}")), ("@r", rol), ("@p", permisoId), ("@l", limiteDeOrigen is { } l ? (object)l : DBNull.Value), ("@ahora", ahora));
                        concesiones++;
                    }
                }

                return Resultado.Correcto((cambiados, concesiones));
            },
            cancelacion);
        return resultado.Valor;
    }

    /// <summary>
    /// «Rol» o «Rol=0»: el rol semilla que trae el permiso y, tras el signo igual, el límite con el que nace. Sin límite, el rol lo trae sin tope; solo los
    /// permisos que admiten límite lo llevan. La matriz da «L» sin cifra, así que el rol nace con 0 y lo que exceda pide autorización (IT-053).
    /// </summary>
    internal static (string Rol, decimal? Limite) SepararLimite(string entrada)
    {
        var corte = entrada.LastIndexOf('=');
        return corte < 0
            ? (entrada, null)
            : (entrada[..corte], decimal.Parse(entrada[(corte + 1)..], System.Globalization.CultureInfo.InvariantCulture));
    }

    private DbCommand Comando(string sql, params (string Nombre, object Valor)[] parametros)
    {
        var comando = operacion.Conexion.CreateCommand();
        comando.CommandText = sql;
        comando.Transaction = operacion.Transaccion;
        foreach (var (nombre, valor) in parametros)
        {
            var parametro = comando.CreateParameter();
            parametro.ParameterName = nombre;
            parametro.Value = valor;
            comando.Parameters.Add(parametro);
        }

        return comando;
    }

    private async Task Ejecutar(string sql, CancellationToken ct, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Comando(sql, parametros);
        _ = await comando.ExecuteNonQueryAsync(ct);
    }
}
