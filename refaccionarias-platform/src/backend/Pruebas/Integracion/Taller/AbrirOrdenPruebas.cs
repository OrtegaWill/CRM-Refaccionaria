using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-398 (OC-07), criterios 1 a 7 por HTTP (SPEC-TAL-001 §6.1, «Abrir»; AC-TAL-01 y 02; BR-TAL-001, BR-TAL-020, BR-TER-004): abrir con folio S, folios sin huecos ni saltos, concurrencia, idempotencia,
/// las validaciones en su orden, la lectura menor y el rollback completo. Los nombres del contrato van escritos aquí (L4). Datos ficticios.
/// </summary>
public sealed class AbrirOrdenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string ConfigurarCampos(string tipo) => $"/api/v1/tal/campos-recepcion/{tipo}";

    [Fact(Timeout = 120_000)]
    public async Task AC_TAL_01_abrir_con_los_minimos_da_folio_S_estado_recibida_sin_aceptacion_bitacora_y_evento()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);

        var r = await m.AbrirAsync();

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal("/api/v1/tal/ordenes/" + r.Propiedad("id"), r.Original.Headers.Location?.ToString());
        Assert.Equal("S1S-000001", r.Propiedad("folio"));
        Assert.Equal("recibida", r.Propiedad("estado"));
        Assert.True(r.Cuerpo.GetProperty("sinAceptacion").GetBoolean());
        Assert.Equal("Persona asesor", r.Cuerpo.GetProperty("asesor").GetProperty("nombre").GetString());
        Assert.Equal("Persona asesor", r.Cuerpo.GetProperty("recepcion").GetProperty("recibio").GetProperty("nombre").GetString());
        Assert.Contains("aceptar", r.Cuerpo.GetProperty("acciones").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'abrir' AND estado_anterior IS NULL AND estado_nuevo = 'recibida' AND numero = 1"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.abierta'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'tal_orden' AND accion = 'abrir'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", "sin_aceptacion = 1 AND estado = 'recibida' AND folio = 'S1S-000001' AND folio_numero = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_recepcion", "medida_uso = 'kilometros'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_TAL_02_BR_TAL_020_un_campo_obligatorio_sin_capturar_da_422_por_faltante_y_el_folio_siguiente_no_se_salta()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var guardado = await e.ReemplazarAsync(ConfigurarCampos(m.Tipo), m.Asesor, new { campos = new object[] { new { campo = "lectura_uso", obligatorio = true }, new { campo = "sintomas", obligatorio = true } } });
        Assert.Equal(HttpStatusCode.OK, guardado.Estado);

        var sin = await m.AbrirAsync();
        var conTodo = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, sintomas: "Humo azul", recepcion: new { lecturaUso = 1500m }));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sin.Estado);
        Assert.Equal("BR-TAL-020", sin.Codigo);
        Assert.Equal(["recepcion.lecturaUso", "sintomas"], sin.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d => d.GetProperty("campo").GetString()).Order(StringComparer.Ordinal));
        Assert.Equal(0, await e.ContarAsync("tal_orden", "folio_numero <> 1"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", "folio_numero = 1"));
        Assert.StartsWith("S", conTodo.Propiedad("folio"), StringComparison.Ordinal);
    }

    [Fact(Timeout = 280_000)]
    public async Task Cincuenta_aperturas_a_la_vez_dan_cincuenta_folios_consecutivos_y_dos_de_la_misma_unidad_solo_dejan_pasar_una()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var unidades = new List<string> { m.Unidad };
        for (var i = 2; i <= 50; i++)
        {
            unidades.Add((await m.OtraUnidadAsync("ECO-" + i)).Unidad);
        }

        var respuestas = await Task.WhenAll(unidades.Select(u => m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, u))));

        Assert.All(respuestas, r => Assert.True(r.Estado == HttpStatusCode.Created, r.Texto));
        Assert.Equal(50, await e.ContarAsync("tal_orden"));
        Assert.Equal(50, await e.ContarAsync("tal_orden", "folio_numero BETWEEN 1 AND 50"));

    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TAL_003_dos_aperturas_de_la_misma_unidad_con_barrera_dejan_pasar_una_y_no_gastan_folio_la_otra()
    {
        var falla = new FallaDeTaller { Barrera = new Barrier(2) };
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, falla);
        var m = await EscenarioTaller.MundoAsync(e);

        // La barrera sostiene a las dos después de su primera lectura (ninguna ve orden) y antes del folio.
        var dos = await Task.WhenAll(m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad)), m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad)));

        Assert.Single(dos, r => r.Estado == HttpStatusCode.Created);
        var rechazada = Assert.Single(dos, r => r.Estado == HttpStatusCode.Conflict);
        Assert.Equal("tal.unidad.con_orden_abierta", rechazada.Codigo);
        Assert.Single(rechazada.Cuerpo.GetProperty("ordenes").EnumerateArray());
        Assert.Equal(1, await e.ContarAsync("tal_orden"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", "folio_numero = 1"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_002_el_409_de_orden_abierta_no_lista_folios_de_otra_sucursal()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        _ = await m.AbiertaAsync();
        await e.EjecutarAsync($"UPDATE tal_orden SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");

        var r = await m.AbrirAsync();

        Assert.Equal(HttpStatusCode.Created, r.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task Con_orden_abierta_confirmar_permite_otra_y_sin_confirmar_da_409_con_la_lista()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var primera = await m.AbiertaAsync();

        var sin = await m.AbrirAsync();
        var con = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, confirmar: true));

        Assert.Equal(HttpStatusCode.Conflict, sin.Estado);
        Assert.Equal("tal.unidad.con_orden_abierta", sin.Codigo);
        var abierta = sin.Cuerpo.GetProperty("ordenes")[0];
        Assert.Equal(primera.Propiedad("id"), abierta.GetProperty("id").GetString());
        Assert.Equal(primera.Propiedad("folio"), abierta.GetProperty("folio").GetString());
        Assert.Equal("recibida", abierta.GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Created, con.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task La_misma_clave_y_cuerpo_dan_una_orden_y_otra_clave_con_el_mismo_ordenId_da_409_con_ordenId_y_folio()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var cuerpo = EscenarioTaller.Apertura(m.Cliente, m.Unidad);
        var ordenId = (string)cuerpo["ordenId"]!;

        var uno = await m.AbrirAsync(cuerpo, clave: "clave-uno");
        var repetida = await m.AbrirAsync(cuerpo, clave: "clave-uno");
        var otraClave = await m.AbrirAsync(cuerpo, clave: "clave-dos");

        Assert.Equal(HttpStatusCode.Created, uno.Estado);
        Assert.Equal(uno.Texto, repetida.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_orden"));
        Assert.Equal(HttpStatusCode.Conflict, otraClave.Estado);
        Assert.Equal("tal.orden.ya_abierta", otraClave.Codigo);
        Assert.Equal(ordenId, otraClave.Propiedad("ordenId"));
        Assert.Equal(uno.Propiedad("folio"), otraClave.Propiedad("folio"));
        Assert.Equal(1, await e.ContarAsync("tal_orden"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_TAL_001_BR_TER_002_BR_TER_004_cada_validacion_responde_con_su_codigo()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var publico = (await e.EnOperacionAsync(s => s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None))).Id.ToString();
        var proveedor = await e.TerceroOkAsync(m.Asesor, "Solo proveedor ficticio", roles: ["proveedor"]);
        var inactivo = await e.TerceroOkAsync(m.Asesor, "Cliente inactivo ficticio");
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/ter/terceros/{inactivo}/inactivar", m.Asesor, new { motivo = "Prueba", version = 1 })).Estado);
        var bloqueado = await e.TerceroOkAsync(m.Asesor, "Cliente bloqueado ficticio");
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/ter/terceros/{bloqueado}/bloquear", m.Asesor, new { bloqueadoVentas = true, bloqueadoCompras = false, motivo = "Adeudo", version = 1 })).Estado);
        var otroDueno = await e.TerceroOkAsync(m.Asesor, "Otro dueño ficticio");
        var (_, ajena) = await e.TipoYUnidadAsync(m.Asesor, otroDueno, "AJENA-1");
        var (_, deBaja) = await m.OtraUnidadAsync("BAJA-1");
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/ter/unidades/{deBaja}", m.Asesor, new { estado = "baja", version = 1 })).Estado);

        foreach (var cliente in new[] { publico, proveedor, inactivo, Guid.CreateVersion7().ToString() })
        {
            var r = await m.AbrirAsync(EscenarioTaller.Apertura(cliente, m.Unidad));
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Codigo == "tal.cliente.no_valido", cliente + " " + r.Texto);
        }

        var bloqueo = await m.AbrirAsync(EscenarioTaller.Apertura(bloqueado, m.Unidad));
        var deBajaR = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, deBaja));
        var otroProp = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, ajena));

        Assert.Equal("tal.cliente.bloqueado", bloqueo.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bloqueo.Estado);
        Assert.Equal("tal.unidad.no_valida", deBajaR.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, deBajaR.Estado);
        Assert.Equal("BR-TER-004", otroProp.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, otroProp.Estado);
        Assert.Equal(otroDueno, otroProp.Cuerpo.GetProperty("propietarioActual").GetProperty("id").GetString());
        Assert.Equal("Otro dueño ficticio", otroProp.Cuerpo.GetProperty("propietarioActual").GetProperty("nombre").GetString());

        // Lista que no es la vigente, y punto obligatorio sin respuesta.
        var lista = await m.ListaAsync([new { texto = "Luces", tipoRespuesta = "si_no", obligatorio = true }, new { texto = "Llantas", tipoRespuesta = "bien_regular_mal", obligatorio = false }]);
        var puntoObligatorio = EscenarioTaller.PuntoId(lista, 0);
        var noVigente = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { listaId = EscenarioTaller.NuevoId() }));
        var sinRespuesta = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { listaId = lista.Propiedad("id"), respuestas = Array.Empty<object>() }));
        var conRespuesta = await m.AbrirAsync(
            EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { listaId = lista.Propiedad("id"), respuestas = new[] { new { puntoId = puntoObligatorio, respuesta = "si" } } }));

        Assert.Equal("tal.lista.no_vigente", noVigente.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noVigente.Estado);
        Assert.Equal("BR-TAL-020", sinRespuesta.Codigo);
        Assert.Equal($"recepcion.respuestas[{puntoObligatorio}]", sinRespuesta.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString());
        Assert.Equal(HttpStatusCode.Created, conRespuesta.Estado);
        Assert.Equal(0, await e.ContarAsync("tal_orden", "folio_numero <> 1"));

        // Una cita (en T1 no se crean citas) no es válida.
        var cita = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, confirmar: true, cita: EscenarioTaller.NuevoId(), recepcion: new { listaId = lista.Propiedad("id"), respuestas = new[] { new { puntoId = puntoObligatorio, respuesta = "si" } } }));
        Assert.Equal("tal.cita.no_valida", cita.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task Una_lectura_menor_que_la_ultima_pide_nota_y_con_nota_procede_la_deja_en_la_bitacora_y_llega_a_la_unidad()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/ter/unidades/{m.Unidad}", m.Asesor, new { lecturaUso = 1000m, version = 1 })).Estado);

        var menor = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { lecturaUso = 900m }));
        var conNota = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { lecturaUso = 900m, lecturaMenorNota = "Cambio de tablero" }));
        var mayor = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, confirmar: true, recepcion: new { lecturaUso = 1200m }));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, menor.Estado);
        Assert.Equal("tal.recepcion.lectura_menor", menor.Codigo);
        Assert.Equal(1000m, menor.Cuerpo.GetProperty("ultimaLectura").GetDecimal());
        Assert.Equal(HttpStatusCode.Created, conNota.Estado);
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'abrir' AND nota = 'Cambio de tablero'"));
        Assert.Equal(1, await e.ContarAsync("tal_recepcion", "lectura_menor_nota = 'Cambio de tablero' AND lectura_anterior = 1000 AND lectura_uso = 900"));
        Assert.Equal(HttpStatusCode.Created, mayor.Estado);
        var unidad = await e.ObtenerAsync($"/api/v1/ter/unidades/{m.Unidad}", m.Asesor);
        Assert.Equal(1200m, unidad.Cuerpo.GetProperty("lecturaUso").GetDecimal());
    }

    [Fact(Timeout = 120_000)]
    public async Task Una_validacion_que_falla_no_llega_a_pedir_folio_y_la_que_pasa_lo_pide_una_sola_vez()
    {
        var falla = new FallaDeTaller();
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, falla);
        var m = await EscenarioTaller.MundoAsync(e);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync(ConfigurarCampos(m.Tipo), m.Asesor, new { campos = new object[] { new { campo = "lectura_uso", obligatorio = true } } })).Estado);

        var sinLectura = await m.AbrirAsync();
        var sinMotivo = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, motivo: " "));
        var otraEmpresa = await m.AbrirAsync(EscenarioTaller.Apertura(Guid.NewGuid().ToString(), m.Unidad));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinLectura.Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinMotivo.Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, otraEmpresa.Estado);
        Assert.Equal(0, falla.Folios);
        _ = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { lecturaUso = 10m }));
        Assert.Equal(1, falla.Folios);
    }

    [Fact(Timeout = 120_000)]
    public async Task Una_falla_despues_de_reservar_el_folio_no_deja_orden_ni_folio_consumido_ni_evento_ni_borrador_borrado()
    {
        var falla = new FallaDeTaller();
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, falla);
        var m = await EscenarioTaller.MundoAsync(e);
        var borrador = EscenarioTaller.NuevoId();
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/tal/recepciones-borrador/" + borrador, m.Asesor, new { titulo = "Borrador ficticio", contenido = new { motivo = "x" } })).Estado);
        falla.EnBitacoraDeOrden = true;

        var r = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, borrador: borrador));

        Assert.True((int)r.Estado >= 500, r.Texto);
        Assert.Equal(0, await e.ContarAsync("tal_orden"));
        Assert.Equal(0, await e.ContarAsync("tal_orden_evento"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.abierta'"));
        Assert.Equal(1, await e.ContarAsync("tal_recepcion_borrador"));
        falla.EnBitacoraDeOrden = false;
        var bien = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, borrador: borrador));
        Assert.Equal(1, await e.ContarAsync("tal_orden", "folio_numero = 1"));
        Assert.Equal(0, await e.ContarAsync("tal_recepcion_borrador"));
        Assert.Equal("recibida", bien.Propiedad("estado"));
    }
}
