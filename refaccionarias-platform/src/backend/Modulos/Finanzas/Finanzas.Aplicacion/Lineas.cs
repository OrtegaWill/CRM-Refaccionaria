using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

public sealed record VencidoDto(bool Bloqueado, int Documentos, decimal Importe, int DiasMaximo);

/// <summary>La línea de crédito de un cliente con su saldo y lo vencido, ya calculados (SPEC-FIN-001 §5.1, «Línea de crédito»).</summary>
public sealed record LineaDeCreditoDto(
    Guid TerceroId, PersonaDto Tercero, decimal Limite, int DiasPlazo, string Estado, decimal Saldo, decimal Disponible, bool Excedido, VencidoDto Vencido, int Version, DateTimeOffset ActualizadoEn);

/// <summary>Cuerpo del <c>PUT /fin/creditos/{terceroId}</c>. Ninguna cifra derivada (saldo, disponible) se acepta como entrada.</summary>
public sealed record PeticionDeLinea(decimal? Limite, decimal? DiasPlazo, string? Estado, string? Motivo, int? Version);

/// <summary>Alta y cambio de la línea de crédito (FR-FIN-001, BR-FIN-001). Límite y plazo los asigna una persona; no hay valor inicial.</summary>
public sealed class AdministrarLineasDeCredito(
    IConexionOperacion operacion, ComandosSql sql, LibroDeCobranza libro, CalculoDeCredito calculo, ITerceros terceros, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public async Task<Resultado<LineaDeCreditoDto>> ObtenerAsync(SesionActual sesion, Guid terceroId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var tercero = await terceros.ObtenerAsync(sesion.EmpresaId, terceroId, cancelacion);
        if (tercero is null)
        {
            return Resultado.Fallo<LineaDeCreditoDto>(ErroresFinanzas.NoExiste());
        }

        var linea = await libro.LeerLineaAsync(sesion.EmpresaId, terceroId, cancelacion);
        return linea is null ? Resultado.Fallo<LineaDeCreditoDto>(ErroresFinanzas.SinLineaDeCredito()) : Resultado.Correcto(await ArmarAsync(sesion.EmpresaId, tercero, linea, cancelacion));
    }

    public async Task<Resultado<(LineaDeCreditoDto Linea, bool Creada)>> GuardarAsync(SesionActual sesion, Guid terceroId, PeticionDeLinea datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        var actor = Actor.De(sesion);
        return await operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.Limite is not { } limite || limite < 0 || !ReglasDeFinanzas.EsImporteValido(limite))
                {
                    errores.Add(new DetalleError("limite", "Es obligatorio, de cero en adelante y de dos decimales como máximo."));
                }

                if (datos.DiasPlazo is not { } plazo || plazo < 0 || plazo != Math.Truncate(plazo) || plazo > 3650)
                {
                    errores.Add(new DetalleError("diasPlazo", "Es obligatorio y entero de cero en adelante (días naturales)."));
                }

                if (datos.Estado is not (null or "activa" or "cancelada"))
                {
                    errores.Add(new DetalleError("estado", "Debe ser activa o cancelada."));
                }

                var motivo = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim();
                if (motivo is { Length: > 200 })
                {
                    errores.Add(new DetalleError("motivo", "No puede pasar de 200 caracteres."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<(LineaDeCreditoDto, bool)>(ErroresFinanzas.DatosInvalidos(errores));
                }

                var tercero = await terceros.ObtenerAsync(actor.EmpresaId, terceroId, ct);
                if (tercero is null)
                {
                    return Resultado.Fallo<(LineaDeCreditoDto, bool)>(ErroresFinanzas.NoExiste());
                }

                if (tercero is not { EsPublicoGeneral: false, Estado: "activo" } || !tercero.Roles.Contains("cliente"))
                {
                    return Resultado.Fallo<(LineaDeCreditoDto, bool)>(ErroresFinanzas.ClienteDeCreditoNoValido());
                }

                var nuevoLimite = datos.Limite!.Value;
                var nuevoPlazo = (int)datos.DiasPlazo!.Value;
                var actual = (await libro.BloquearClienteAsync(actor.EmpresaId, terceroId, ct)).Linea;
                var estado = datos.Estado ?? actual?.Estado ?? "activa";
                if (estado == "cancelada" && actual?.Estado != "cancelada" && motivo is null)
                {
                    return Resultado.Fallo<(LineaDeCreditoDto, bool)>(ErroresFinanzas.MotivoDeCancelacionRequerido());
                }

                if (actual is null)
                {
                    var id = identificadores.Nuevo();
                    try
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO fin_linea_credito (id, empresa_id, tercero_id, limite, dias_plazo, estado, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @t, @l, @p, @est, " + Utiles.ValoresDeCreacion + ")",
                            ct, Utiles.Origen(actor, reloj.Ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@t", terceroId), ("@l", nuevoLimite), ("@p", nuevoPlazo), ("@est", estado)));
                    }
                    catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                    {
                        return Resultado.Fallo<(LineaDeCreditoDto, bool)>(ErroresFinanzas.VersionObsoleta());
                    }

                    var creada = (await libro.LeerLineaAsync(actor.EmpresaId, terceroId, ct))!;
                    await registro.BitacoraAsync("fin_linea_credito", id, "crear", null, Foto(creada, motivo), ct);
                    await PublicarAsync(actor, creada, estado == "cancelada", 0m, ct);
                    return Resultado.Correcto((await ArmarAsync(actor.EmpresaId, tercero, creada, ct), true));
                }

                if (datos.Version is null)
                {
                    return Resultado.Fallo<(LineaDeCreditoDto, bool)>(ErroresFinanzas.DatoInvalido("version", "Es obligatoria."));
                }

                if (datos.Version != actual.Version)
                {
                    return Resultado.Fallo<(LineaDeCreditoDto, bool)>(ErroresFinanzas.VersionObsoleta());
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE fin_linea_credito SET limite = @l, dias_plazo = @p, estado = @est, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                    ct, Utiles.Origen(actor, reloj.Ahora).Con(("@l", nuevoLimite), ("@p", nuevoPlazo), ("@est", estado), ("@id", actual.Id), ("@e", actor.EmpresaId)));
                var cambiada = (await libro.LeerLineaAsync(actor.EmpresaId, terceroId, ct))!;
                await registro.BitacoraAsync("fin_linea_credito", actual.Id, estado != actual.Estado ? "cambiar_estado" : "editar", Foto(actual, null), Foto(cambiada, motivo), ct);
                await PublicarAsync(actor, cambiada, estado == "cancelada" && actual.Estado != "cancelada", 0m, ct);
                return Resultado.Correcto((await ArmarAsync(actor.EmpresaId, tercero, cambiada, ct), false));
            },
            cancelacion);
    }

    private static Dictionary<string, object?> Foto(LineaFila l, string? motivo) =>
        new() { ["limite"] = l.Limite, ["dias_plazo"] = l.DiasPlazo, ["estado"] = l.Estado, ["motivo"] = motivo };

    private async Task PublicarAsync(Actor actor, LineaFila linea, bool seCancelo, decimal saldoAlCancelar, CancellationToken cancelacion)
    {
        await registro.EventoAsync(
            actor, EventosDeFinanzas.LineaCreditoActualizada,
            new { lineaCreditoId = linea.Id, terceroId = linea.TerceroId, limite = linea.Limite, diasPlazo = linea.DiasPlazo, estado = linea.Estado, version = linea.Version, creadoEn = linea.CreadoEn }, cancelacion);
        if (seCancelo)
        {
            var saldo = await libro.SaldoDelClienteAsync(actor.EmpresaId, linea.TerceroId, cancelacion);
            await registro.EventoAsync(actor, EventosDeFinanzas.CreditoBloqueado, new { terceroId = linea.TerceroId, motivo = "cancelada", saldo, limite = linea.Limite }, cancelacion);
        }
    }

    private async Task<LineaDeCreditoDto> ArmarAsync(Guid empresaId, TerceroResumen tercero, LineaFila linea, CancellationToken cancelacion)
    {
        var (saldo, documentos, vencido, dias) = await calculo.SaldosAsync(empresaId, linea.TerceroId, cancelacion);
        return new LineaDeCreditoDto(
            linea.TerceroId, new PersonaDto(tercero.Id, tercero.Nombre), linea.Limite, linea.DiasPlazo, linea.Estado, saldo, ReglasDeFinanzas.Disponible(linea.Limite, saldo),
            ReglasDeFinanzas.Excedido(linea.Limite, saldo), new VencidoDto(documentos > 0, documentos, vencido, dias), linea.Version, linea.ActualizadoEn ?? linea.CreadoEn);
    }
}
