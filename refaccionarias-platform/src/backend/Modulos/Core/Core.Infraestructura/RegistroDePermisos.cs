using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Infraestructura;

/// <summary>
/// Registro de los permisos que declaran los módulos (hueco 5 de SC-010). Idempotente: arrancar dos veces no duplica nada, y
/// nada se borra. El identificador de un permiso nuevo sale de su código, de modo que es el mismo en todas las sucursales y en la
/// base central (<c>core/0003</c>); los permisos sembrados por migración conservan el suyo.
/// </summary>
internal sealed class RegistroDePermisos(IConexionOperacion operacion, CoreContexto contexto, IReloj reloj) : IRegistroDePermisos
{
    private static readonly Guid EspacioDeNombres = Guid.Parse("6f1c0e5a-3d9b-4c52-9a77-2b8d0c4e91aa");

    /// <summary>Identificador estable de un permiso, derivado de su código (SHA-256, versión 8 de RFC 9562).</summary>
    public static Guid IdentificadorDe(string codigo)
    {
        var entrada = EspacioDeNombres.ToByteArray(bigEndian: true).Concat(Encoding.UTF8.GetBytes(codigo)).ToArray();
        var bytes = SHA256.HashData(entrada)[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    public async Task<(int Permisos, int Concesiones)> RegistrarAsync(IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(modulos);
        var declaraciones = modulos.SelectMany(m => m.Permisos.Select(p => (Modulo: m.Codigo, Permiso: p))).ToList();
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = reloj.Ahora;
                var origen = OrigenDelCambio.Anonimo;
                var existentes = await contexto.Permisos.ToDictionaryAsync(p => p.Codigo, StringComparer.Ordinal, ct);
                var cambiados = 0;
                foreach (var (modulo, declarado) in declaraciones)
                {
                    if (existentes.TryGetValue(declarado.Codigo, out var actual))
                    {
                        cambiados += actual.Actualizar(declarado.Descripcion, declarado.AdmiteLimite, ahora, origen) ? 1 : 0;
                        continue;
                    }

                    var nuevo = Permiso.Declarar(IdentificadorDe(declarado.Codigo), declarado.Codigo, modulo, declarado.Descripcion, declarado.AdmiteLimite, ahora, origen);
                    contexto.Permisos.Add(nuevo);
                    existentes[declarado.Codigo] = nuevo;
                    cambiados++;
                }

                await contexto.SaveChangesAsync(ct);

                var concesiones = 0;
                foreach (var grupo in declaraciones.Where(d => d.Permiso.RolesDeOrigen.Count > 0))
                {
                    foreach (var nombreRol in grupo.Permiso.RolesDeOrigen)
                    {
                        var rol = await contexto.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.EsSemilla && r.Nombre == nombreRol, ct);
                        if (rol is null)
                        {
                            continue;
                        }

                        var permisoId = existentes[grupo.Permiso.Codigo].Id;
                        if (await contexto.RolesPermisos.AnyAsync(c => c.RolId == rol.Id && c.PermisoId == permisoId, ct))
                        {
                            continue;
                        }

                        contexto.RolesPermisos.Add(RolPermiso.Crear(
                            IdentificadorDe($"{rol.Id}|{grupo.Permiso.Codigo}"), rol.Id, permisoId, null, ahora, origen));
                        concesiones++;
                    }
                }

                await contexto.SaveChangesAsync(ct);
                return Resultado.Correcto((cambiados, concesiones));
            },
            cancelacion);
        return resultado.Valor;
    }
}
