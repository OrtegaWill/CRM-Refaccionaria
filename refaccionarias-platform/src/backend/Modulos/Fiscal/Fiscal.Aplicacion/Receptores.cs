using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Fiscal.Aplicacion;

public sealed record ReceptorDto(Guid TerceroId, string Rfc, string Nombre, string RegimenFiscal, string CodigoPostal, string? UsoHabitual, string? Correo, int Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeReceptor(string? Rfc, string? Nombre, string? RegimenFiscal, string? CodigoPostal, string? UsoHabitual, string? Correo, int? Version);

/// <summary>
/// Datos fiscales del receptor (SPEC-FIS-001 §6.1 punto 6, <c>PUT /receptores/{terceroId}</c>). Valida el RFC con el patrón del esquema del SAT y su longitud según el tipo de persona, que régimen,
/// código postal y uso existan y estén vigentes en el catálogo, y que el uso admita ese régimen y ese tipo de persona según las columnas normalizadas del catálogo (<see cref="CatalogosDelSat"/>).
/// El nombre se guarda como viene, recortado y en mayúsculas; no se le agrega ni se le quita el régimen de capital. El RFC genérico se rechaza aquí, y también guardar datos en el «público en general»
/// (A-P3, DEC-209); una fila anterior se puede leer, no se borra y al facturar cuenta como sin datos. Que el nombre y el código postal coincidan
/// con el SAT solo lo sabe el timbrado. El tercero es de la empresa (BR-CORE-001).
/// </summary>
public sealed class AdministrarReceptores(
    IConexionOperacion operacion, ComandosSql sql, RegistroFiscal registro, IReloj reloj, IGeneradorIdentificador identificadores, ApoyoFiscal apoyo, ConsultaDeCatalogos catalogos, ITerceros terceros)
{
    private const string Columnas = "tercero_id, rfc, nombre, regimen_fiscal, codigo_postal, uso_habitual, correo, version";

    public async Task<Resultado<ReceptorDto>> ObtenerAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion)
    {
        var fila = await CargarAsync(empresaId, terceroId, bloquear: false, cancelacion);
        return fila is null ? Resultado.Fallo<ReceptorDto>(ErroresFiscales.NoExiste("Receptor")) : Resultado.Correcto(fila);
    }

    public Task<Resultado<ReceptorDto>> GuardarAsync(SesionActual sesion, Guid terceroId, PeticionDeReceptor datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var tercero = await terceros.ObtenerAsync(sesion.EmpresaId, terceroId, ct);
                if (tercero is null)
                {
                    return Resultado.Fallo<ReceptorDto>(ErroresFiscales.NoExiste("Tercero"));
                }

                if (tercero.EsPublicoGeneral)
                {
                    return Resultado.Fallo<ReceptorDto>(ErroresFiscales.ReceptorPublicoEnGeneral());
                }

                var errores = new List<DetalleError>();
                var rfc = ReglasDeRfc.Normalizar(datos.Rfc);
                if (!ReglasDeRfc.TieneFormato(rfc))
                {
                    errores.Add(new DetalleError("rfc", "No tiene el formato de RFC del SAT."));
                }
                else if (ReglasDeRfc.EsGenerico(rfc))
                {
                    errores.Add(new DetalleError("rfc", "El RFC genérico no se guarda como receptor: la venta va a la factura global (BR-FIS-001)."));
                }

                var nombre = (datos.Nombre ?? string.Empty).Trim().ToUpperInvariant();
                if (nombre.Length == 0 || nombre.Length > 300)
                {
                    errores.Add(new DetalleError("nombre", "Es obligatorio y mide 300 caracteres como máximo."));
                }

                var regimen = (datos.RegimenFiscal ?? string.Empty).Trim();
                var cp = (datos.CodigoPostal ?? string.Empty).Trim();
                var uso = string.IsNullOrWhiteSpace(datos.UsoHabitual) ? null : datos.UsoHabitual.Trim();
                var correo = string.IsNullOrWhiteSpace(datos.Correo) ? null : datos.Correo.Trim();
                if (regimen.Length == 0)
                {
                    errores.Add(new DetalleError("regimenFiscal", "Es obligatorio."));
                }

                if (cp.Length != 5 || !cp.All(char.IsAsciiDigit))
                {
                    errores.Add(new DetalleError("codigoPostal", "Son cinco dígitos."));
                }

                if (correo is not null && (correo.Length > 200 || !correo.Contains('@', StringComparison.Ordinal)))
                {
                    errores.Add(new DetalleError("correo", "No es una dirección de correo válida."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ReceptorDto>(ErroresFiscales.DatosInvalidos(errores));
                }

                var version = await apoyo.CatalogoVigenteAsync(ct);
                if (!version.EsCorrecto)
                {
                    return Resultado.Fallo<ReceptorDto>(version.Error!);
                }

                var hoy = await apoyo.HoyAsync(ct);
                var moral = ReglasDeRfc.EsMoral(rfc);
                var regimenes = await catalogos.EvaluarUnaAsync(version.Valor.Id, CatalogosDelSat.RegimenFiscal, regimen, hoy, ct);
                if (regimenes.Estado != EstadoDeClave.Vigente)
                {
                    errores.Add(new DetalleError("regimenFiscal", "No está vigente en el catálogo c_RegimenFiscal."));
                }
                else if (!AdmitePersona(regimenes.Valor!, moral))
                {
                    errores.Add(new DetalleError("regimenFiscal", moral ? "El régimen no es de persona moral." : "El régimen no es de persona física."));
                }

                if ((await catalogos.EvaluarUnaAsync(version.Valor.Id, CatalogosDelSat.CodigoPostal, cp, hoy, ct)).Estado != EstadoDeClave.Vigente)
                {
                    errores.Add(new DetalleError("codigoPostal", "No está vigente en el catálogo c_CodigoPostal."));
                }

                if (uso is not null)
                {
                    var usos = await catalogos.EvaluarUnaAsync(version.Valor.Id, CatalogosDelSat.UsoCfdi, uso, hoy, ct);
                    if (usos.Estado != EstadoDeClave.Vigente)
                    {
                        errores.Add(new DetalleError("usoHabitual", "No está vigente en el catálogo c_UsoCFDI."));
                    }
                    else if (!AdmitePersona(usos.Valor!, moral))
                    {
                        errores.Add(new DetalleError("usoHabitual", "El uso no admite este tipo de persona."));
                    }
                    else if (usos.Valor!.Atributos.TryGetValue(CatalogosDelSat.AtributoRegimenes, out var lista)
                        && !lista.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(regimen, StringComparer.Ordinal))
                    {
                        errores.Add(new DetalleError("usoHabitual", "El uso no admite ese régimen fiscal."));
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ReceptorDto>(ErroresFiscales.DatosInvalidos(errores));
                }

                var anterior = await CargarAsync(sesion.EmpresaId, terceroId, bloquear: true, ct);
                var ahora = Utiles.Truncar(reloj.Ahora);
                if (anterior is null)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO fis_receptor (id, empresa_id, tercero_id, rfc, nombre, regimen_fiscal, codigo_postal, uso_habitual, correo, creado_en, creado_por, dispositivo_id, version) "
                        + "VALUES (@id, @e, @t, @rfc, @nombre, @regimen, @cp, @uso, @correo, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@t", terceroId), ("@rfc", rfc), ("@nombre", nombre), ("@regimen", regimen), ("@cp", cp), ("@uso", uso), ("@correo", correo)]);
                }
                else
                {
                    if (datos.Version is null)
                    {
                        return Resultado.Fallo<ReceptorDto>(ErroresFiscales.DatoInvalido("version", "Es obligatoria al corregir los datos fiscales."));
                    }

                    if (datos.Version != anterior.Version)
                    {
                        return Resultado.Fallo<ReceptorDto>(ErroresFiscales.VersionObsoleta("Receptor"));
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_receptor SET rfc = @rfc, nombre = @nombre, regimen_fiscal = @regimen, codigo_postal = @cp, uso_habitual = @uso, correo = @correo, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 "
                        + "WHERE empresa_id = @e AND tercero_id = @t",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@e", sesion.EmpresaId), ("@t", terceroId), ("@rfc", rfc), ("@nombre", nombre), ("@regimen", regimen), ("@cp", cp), ("@uso", uso), ("@correo", correo)]);
                }

                var guardado = (await CargarAsync(sesion.EmpresaId, terceroId, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "fis_receptor", terceroId, anterior is null ? "alta" : "cambio",
                    anterior is null ? null : new Dictionary<string, object?> { ["rfc"] = anterior.Rfc, ["regimenFiscal"] = anterior.RegimenFiscal, ["codigoPostal"] = anterior.CodigoPostal },
                    new Dictionary<string, object?> { ["rfc"] = guardado.Rfc, ["regimenFiscal"] = guardado.RegimenFiscal, ["codigoPostal"] = guardado.CodigoPostal }, ct);
                return Resultado.Correcto(guardado);
            },
            cancelacion);
    }

    /// <summary>Si el catálogo trae la columna del tipo de persona y vale <c>0</c>, no la admite; sin la columna no hay con qué comprobar y se admite.</summary>
    private static bool AdmitePersona(ValorDeCatalogo valor, bool moral) =>
        !valor.Atributos.TryGetValue(moral ? CatalogosDelSat.AtributoMoral : CatalogosDelSat.AtributoFisica, out var admite) || admite == "1";

    private async Task<ReceptorDto?> CargarAsync(Guid empresaId, Guid terceroId, bool bloquear, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Columnas} FROM fis_receptor WHERE empresa_id = @e AND tercero_id = @t" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new ReceptorDto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4), Utiles.TextoONulo(l, 5), Utiles.TextoONulo(l, 6), l.GetInt32(7)), cancelacion, ("@e", empresaId), ("@t", terceroId)));
}
