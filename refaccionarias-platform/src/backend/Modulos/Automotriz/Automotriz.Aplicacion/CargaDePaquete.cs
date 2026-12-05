using System.Globalization;
using Plataforma.Automotriz.Dominio;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

internal sealed record Carga(SesionActual Sesion, Guid Id, int Numero, DateTimeOffset Ahora, IReadOnlyList<ReglaDeMarca> Reglas);

internal sealed record ErrorFila(string Seccion, int Fila, string? Columna, string Codigo, string Mensaje);

/// <summary>
/// Validación completa del paquete antes de tocar nada (SPEC-AUT-001 §5.1, «Proceso»): llaves repetidas, referencias que no existen ni en el paquete ni en el
/// catálogo visible, valores fuera de catálogo, motor obligatorio (BR-AUT-002) y ciclos de sustitución dentro del paquete. Solo lee.
/// </summary>
internal sealed class ValidadorDePaquete(ComandosSql sql, Guid empresa, IReadOnlyList<ReglaDeMarca> reglas, IConceptos conceptos)
{
    private readonly List<ErrorFila> errores = [];
    private readonly HashSet<string> marcas = [];
    private readonly HashSet<string> modelos = [];
    private readonly HashSet<string> configuraciones = [];
    private readonly Dictionary<string, bool> tipos = [];
    private readonly Dictionary<string, string> partes = [];

    public async Task<List<ErrorFila>> ValidarAsync(IReadOnlyList<SeccionDePaquete> secciones, CancellationToken ct)
    {
        var por = secciones.ToDictionary(s => s.Nombre, StringComparer.Ordinal);
        foreach (var nombre in new[] { LectorDePaquete.Marcas, LectorDePaquete.Modelos, LectorDePaquete.Configuraciones, LectorDePaquete.TiposParte, LectorDePaquete.Partes, LectorDePaquete.Aplicaciones, LectorDePaquete.ReferenciasCruzadas, LectorDePaquete.Sinonimos, LectorDePaquete.Vinculos, LectorDePaquete.NumerosAlternos })
        {
            if (!por.TryGetValue(nombre, out var s))
            {
                continue;
            }

            var (obligatorias, _) = LectorDePaquete.Secciones[nombre];
            var faltantes = obligatorias.Where(c => !s.Columnas.Contains(c)).ToList();
            foreach (var c in faltantes)
            {
                errores.Add(new ErrorFila(nombre, 1, c, ErroresAutomotriz.PaqueteColumnaFaltante, $"Falta la columna «{c}»."));
            }

            if (faltantes.Count > 0)
            {
                continue;
            }

            var llaves = new HashSet<string>();
            var grafo = new Dictionary<string, HashSet<string>>();
            if (nombre == LectorDePaquete.ReferenciasCruzadas)
            {
                // BR-AUT-004: el ciclo también se busca contra lo ya guardado que seguirá efectivo: lo manual de la empresa y lo de la plataforma. Lo de versiones anteriores
                // de la empresa lo reemplaza este paquete (lo que no trae se cierra), así que no cuenta.
                foreach (var (o, d) in await sql.ListarAsync(
                    "SELECT r.numero_origen_normalizado, r.numero_destino_normalizado FROM aut_referencia_cruzada r " + SqlDeAutomotriz.UnirVersionActiva("r", "va")
                    + $" WHERE r.tipo = 'sustitucion' AND {SqlDeAutomotriz.Visible("r")} AND {SqlDeAutomotriz.Efectiva("r", "va")} AND (r.empresa_id IS NULL OR r.version_desde IS NULL)",
                    l => (l.GetString(0), l.GetString(1)), ct, ("@e", empresa)))
                {
                    if (!grafo.TryGetValue(o, out var salidas))
                    {
                        grafo[o] = salidas = [];
                    }

                    _ = salidas.Add(d);
                }
            }

            foreach (var f in s.Filas)
            {
                var antes = errores.Count;
                var llave = await ValidarFilaAsync(nombre, f, grafo, ct);
                if (errores.Count == antes && llave is not null && !llaves.Add(llave))
                {
                    Error(nombre, f, null, ErroresAutomotriz.PaqueteFilaRepetida, "La misma llave natural viene dos veces en el archivo (BR-AUT-005).");
                }
            }
        }

        return errores;
    }

    private void Error(string seccion, FilaDePaquete f, string? columna, string codigo, string mensaje) => errores.Add(new ErrorFila(seccion, f.Numero, columna, codigo, mensaje));

    private string Texto(string seccion, FilaDePaquete f, string columna, int maximo, bool obligatorio)
    {
        var v = f.Valor(columna);
        if (v.Length == 0)
        {
            if (obligatorio)
            {
                Error(seccion, f, columna, ErroresAutomotriz.PaqueteValorNoValido, "Es obligatorio.");
            }
        }
        else if (v.Length > maximo || v.Any(char.IsControl))
        {
            Error(seccion, f, columna, ErroresAutomotriz.PaqueteValorNoValido, $"No puede pasar de {maximo} caracteres ni llevar caracteres de control.");
            return string.Empty;
        }

        return v;
    }

    private string? Numero(string seccion, FilaDePaquete f, string columna, string marcaParte)
    {
        var v = Texto(seccion, f, columna, 100, true);
        if (v.Length == 0)
        {
            return null;
        }

        var normalizado = NormalizadorNumeroParte.Normalizar(v, reglas.FirstOrDefault(r => r.MarcaParte == marcaParte));
        if (normalizado.Length == 0)
        {
            Error(seccion, f, columna, ErroresAutomotriz.NumeroVacio, "No deja ningún carácter al normalizarlo (BR-AUT-003).");
            return null;
        }

        return normalizado;
    }

    private async Task<string?> ValidarFilaAsync(string seccion, FilaDePaquete f, Dictionary<string, HashSet<string>> grafo, CancellationToken ct)
    {
        switch (seccion)
        {
            case LectorDePaquete.Marcas:
                {
                    var clave = Texto(seccion, f, "clave", 100, true);
                    _ = Texto(seccion, f, "nombre", 200, true);
                    _ = marcas.Add(clave);
                    return clave;
                }

            case LectorDePaquete.Modelos:
                {
                    var marca = Texto(seccion, f, "marca", 100, true);
                    var clave = Texto(seccion, f, "clave", 100, true);
                    _ = Texto(seccion, f, "nombre", 200, true);
                    if (marca.Length > 0 && !marcas.Contains(marca) && !await ExisteAsync("aut_marca_vehiculo x WHERE {V} AND x.clave = @a", ct, ("@a", marca)))
                    {
                        Error(seccion, f, "marca", ErroresAutomotriz.PaqueteReferenciaNoValida, "La marca no existe ni en el paquete ni en el catálogo.");
                    }

                    _ = modelos.Add(marca + "|" + clave);
                    return marca + "|" + clave;
                }

            case LectorDePaquete.Configuraciones:
                {
                    var (marca, modelo) = (Texto(seccion, f, "marca", 100, true), Texto(seccion, f, "modelo", 100, true));
                    var anio = Anio(seccion, f);
                    var motor = Texto(seccion, f, "motor", 100, false);
                    var region = Texto(seccion, f, "region", 10, false);
                    region = region.Length == 0 ? "MX" : region;
                    if (marca.Length > 0 && modelo.Length > 0 && !modelos.Contains(marca + "|" + modelo) && !await ExisteAsync(
                        "aut_modelo_vehiculo x JOIN aut_marca_vehiculo a ON a.id = x.marca_id WHERE {V} AND a.clave = @a AND x.clave = @b", ct, ("@a", marca), ("@b", modelo)))
                    {
                        Error(seccion, f, "modelo", ErroresAutomotriz.PaqueteReferenciaNoValida, "El modelo no existe ni en el paquete ni en el catálogo.");
                    }

                    var llave = string.Join('|', marca, modelo, anio, motor, region);
                    _ = configuraciones.Add(llave);
                    return llave;
                }

            case LectorDePaquete.TiposParte:
                {
                    var clave = Texto(seccion, f, "clave", 100, true);
                    _ = Texto(seccion, f, "nombre", 200, true);
                    var nivel = f.Valor("nivel");
                    if (nivel is not ("categoria" or "grupo" or "tipo"))
                    {
                        Error(seccion, f, "nivel", ErroresAutomotriz.PaqueteValorNoValido, "Valores: categoria, grupo, tipo.");
                    }

                    var padre = Texto(seccion, f, "padre", 100, false);
                    if (padre.Length > 0 && padre == clave)
                    {
                        Error(seccion, f, "padre", ErroresAutomotriz.PaqueteValorNoValido, "Un tipo no puede ser su propio padre.");
                    }

                    var depende = Booleano(f.Valor("dependeDeMotor"));
                    if (depende is null)
                    {
                        Error(seccion, f, "dependeDeMotor", ErroresAutomotriz.PaqueteValorNoValido, "Valores: true, false.");
                    }

                    // DEC-213 (C-01): vacío no cambia lo guardado; solo un tipo nuevo toma «true» por omisión.
                    // Un tipo de la plataforma no se cambia desde el paquete: vale lo guardado (BR-AUT-002).
                    var guardado = await TipoGuardadoAsync(clave, ct);
                    tipos[clave] = guardado is { Propio: false } || f.Valor("dependeDeMotor").Length == 0 ? guardado?.Depende ?? true : depende ?? true;
                    return clave;
                }

            case LectorDePaquete.Partes:
                {
                    var marcaParte = Texto(seccion, f, "marcaParte", 100, false);
                    var normalizado = Numero(seccion, f, "numero", marcaParte);
                    _ = Texto(seccion, f, "descripcion", 500, false);
                    var tipo = Texto(seccion, f, "tipoParte", 100, true);
                    if (tipo.Length > 0 && !tipos.ContainsKey(tipo) && !await ExisteAsync("aut_tipo_parte x WHERE {V} AND x.clave = @a", ct, ("@a", tipo)))
                    {
                        Error(seccion, f, "tipoParte", ErroresAutomotriz.PaqueteReferenciaNoValida, "El tipo de parte no existe ni en el paquete ni en el catálogo.");
                    }

                    if (normalizado is null)
                    {
                        return null;
                    }

                    if (tipo.Length > 0 && await TipoDeParteGuardadaAsync(normalizado, marcaParte, tipo, ct) is { EsElDeLaFila: false })
                    {
                        Error(seccion, f, "tipoParte", ErroresAutomotriz.PaqueteValorNoValido, "La parte ya existe con otro tipo y el paquete no lo cambia (BR-AUT-002).");
                    }

                    partes[normalizado + "|" + marcaParte] = tipo;
                    return normalizado + "|" + marcaParte;
                }

            case LectorDePaquete.Aplicaciones:
                return await ValidarAplicacionAsync(f, ct);
            case LectorDePaquete.Sinonimos:
                return await ValidarSinonimoAsync(f, ct);
            case LectorDePaquete.Vinculos:
                return await ValidarVinculoAsync(f, ct);
            case LectorDePaquete.NumerosAlternos:
                {
                    const string S = LectorDePaquete.NumerosAlternos;
                    var codigo = await ConceptoAsync(S, f, ct);
                    var numero = Numero(S, f, "numero", string.Empty);
                    return codigo is null || numero is null ? null : codigo + "|" + numero;
                }

            default:
                return ValidarReferencia(f, grafo);
        }
    }

    /// <summary>
    /// El concepto de la fila, si existe, está activo y es un producto (<c>aut.paquete.concepto_no_existe</c>). Devuelve su identificador para la llave de repetidos:
    /// CAT admite el mismo concepto con otras mayúsculas, por su código secundario o por el de barras (BR-AUT-005).
    /// </summary>
    private async Task<string?> ConceptoAsync(string seccion, FilaDePaquete f, CancellationToken ct)
    {
        var codigo = Texto(seccion, f, "codigoConcepto", 100, true);
        if (codigo.Length == 0)
        {
            return null;
        }

        if (await conceptos.BuscarPorCodigoAsync(empresa, codigo, ct) is not { Estado: not "inactivo", Tipo: "producto" } concepto)
        {
            Error(seccion, f, "codigoConcepto", ErroresAutomotriz.PaqueteConceptoNoExiste, "CAT no tiene un producto activo con ese código.");
            return null;
        }

        return concepto.Id.ToString();
    }

    /// <summary>La parte de referencia (número normalizado y marca de la parte) existe en el paquete o en el catálogo visible.</summary>
    private async Task<string?> ParteExistenteAsync(string seccion, FilaDePaquete f, string columnaNumero, CancellationToken ct)
    {
        var marcaParte = Texto(seccion, f, "marcaParte", 100, false);
        var normalizado = Numero(seccion, f, columnaNumero, marcaParte);
        if (normalizado is null)
        {
            return null;
        }

        if (!partes.ContainsKey(normalizado + "|" + marcaParte)
            && !await ExisteAsync("aut_parte_referencia x WHERE {V} AND x.numero_normalizado = @n AND x.marca_parte_clave = @m", ct, ("@n", normalizado), ("@m", marcaParte)))
        {
            Error(seccion, f, columnaNumero, ErroresAutomotriz.PaqueteReferenciaNoValida, "La parte no existe ni en el paquete ni en el catálogo.");
            return null;
        }

        return normalizado + "|" + marcaParte;
    }

    private async Task<string?> ValidarVinculoAsync(FilaDePaquete f, CancellationToken ct)
    {
        const string S = LectorDePaquete.Vinculos;
        var codigo = await ConceptoAsync(S, f, ct);
        var parte = await ParteExistenteAsync(S, f, "numeroParte", ct);
        if (f.Valor("tipoOpcion") is not ("original" or "equivalente" or "generica"))
        {
            Error(S, f, "tipoOpcion", ErroresAutomotriz.PaqueteValorNoValido, "Valores: original, equivalente, generica.");
        }

        return codigo is null || parte is null ? null : codigo + "|" + parte;
    }

    private async Task<string?> ValidarSinonimoAsync(FilaDePaquete f, CancellationToken ct)
    {
        const string S = LectorDePaquete.Sinonimos;
        var termino = Texto(S, f, "termino", 100, true);
        var normalizado = NormalizadorNumeroParte.Normalizar(termino);
        if (termino.Length > 0 && normalizado.Length == 0)
        {
            Error(S, f, "termino", ErroresAutomotriz.NumeroVacio, "No deja ningún carácter al normalizarlo.");
        }

        var tipo = Texto(S, f, "tipoParte", 100, false);
        var tieneNumero = f.Valor("numeroParte").Length > 0;
        if ((tipo.Length > 0) == tieneNumero)
        {
            Error(S, f, tieneNumero ? "tipoParte" : "numeroParte", ErroresAutomotriz.PaqueteValorNoValido, "El destino es un tipo de parte o una parte, uno solo.");
            return null;
        }

        string? destino;
        if (tieneNumero)
        {
            destino = await ParteExistenteAsync(S, f, "numeroParte", ct);
        }
        else
        {
            destino = tipos.ContainsKey(tipo) || await ExisteAsync("aut_tipo_parte x WHERE {V} AND x.clave = @a", ct, ("@a", tipo)) ? "T:" + tipo : null;
            if (destino is null)
            {
                Error(S, f, "tipoParte", ErroresAutomotriz.PaqueteReferenciaNoValida, "El tipo de parte no existe ni en el paquete ni en el catálogo.");
            }
        }

        return destino is null || normalizado.Length == 0 ? null : normalizado + "|" + destino;
    }

    private async Task<string?> ValidarAplicacionAsync(FilaDePaquete f, CancellationToken ct)
    {
        const string S = LectorDePaquete.Aplicaciones;
        var marcaParte = Texto(S, f, "marcaParte", 100, false);
        var normalizado = Numero(S, f, "numeroParte", marcaParte);
        var (marca, modelo) = (Texto(S, f, "marca", 100, true), Texto(S, f, "modelo", 100, true));
        var anio = Anio(S, f);
        var motor = Texto(S, f, "motor", 100, false);
        var region = Texto(S, f, "region", 10, false);
        region = region.Length == 0 ? "MX" : region;
        var posicion = f.Valor("posicion");
        var lado = f.Valor("lado");
        if (!CatalogosDeAutomotriz.EsPosicion(posicion))
        {
            Error(S, f, "posicion", ErroresAutomotriz.PaqueteValorNoValido, "Valores: " + string.Join(", ", CatalogosDeAutomotriz.Posiciones) + ".");
        }

        if (!CatalogosDeAutomotriz.EsLado(lado))
        {
            Error(S, f, "lado", ErroresAutomotriz.PaqueteValorNoValido, "Valores: " + string.Join(", ", CatalogosDeAutomotriz.Lados) + ".");
        }

        _ = Texto(S, f, "nota", 500, false);
        _ = Texto(S, f, "fuente", 200, true);
        if (normalizado is null || marca.Length == 0 || modelo.Length == 0)
        {
            return null;
        }

        // La aplicación toma el tipo guardado de una parte que ya existe, no el que diga el paquete. Solo un tipo propio puede cambiar su «depende del motor»
        // en este mismo paquete (se aplica al activar, junto con la aplicación).
        bool? dependeDeMotor = null;
        var llaveParte = normalizado + "|" + marcaParte;
        if (await TipoDeParteGuardadaAsync(normalizado, marcaParte, string.Empty, ct) is { } guardado)
        {
            dependeDeMotor = guardado.Propio && tipos.TryGetValue(guardado.Clave, out var nuevo) ? nuevo : guardado.Depende;
        }
        else if (partes.TryGetValue(llaveParte, out var tipoClave))
        {
            dependeDeMotor = tipos.TryGetValue(tipoClave, out var d) ? d : (await TipoGuardadoAsync(tipoClave, ct))?.Depende;
        }
        else
        {
            Error(S, f, "numeroParte", ErroresAutomotriz.PaqueteReferenciaNoValida, "La parte no existe ni en el paquete ni en el catálogo.");
        }

        var llaveConfig = string.Join('|', marca, modelo, anio, motor, region);
        if (!configuraciones.Contains(llaveConfig) && !await ExisteAsync(
            "aut_configuracion x JOIN aut_modelo_vehiculo m ON m.id = x.modelo_id JOIN aut_marca_vehiculo a ON a.id = m.marca_id WHERE {V} AND a.clave = @a AND m.clave = @b AND x.anio = @c AND x.motor_clave = @d AND x.region = @r",
            ct, ("@a", marca), ("@b", modelo), ("@c", int.TryParse(anio, CultureInfo.InvariantCulture, out var an) ? an : 0), ("@d", motor), ("@r", region)))
        {
            Error(S, f, "marca", ErroresAutomotriz.PaqueteReferenciaNoValida, "La configuración (marca, modelo, año, motor y región) no existe ni en el paquete ni en el catálogo.");
        }

        if (dependeDeMotor == true && motor.Length == 0)
        {
            Error(S, f, "motor", ErroresAutomotriz.PaqueteMotorRequerido, "El tipo de esta parte depende del motor y la configuración no lo trae (BR-AUT-002).");
        }

        return string.Join('|', llaveParte, llaveConfig, posicion, lado);
    }

    private string? ValidarReferencia(FilaDePaquete f, Dictionary<string, HashSet<string>> grafo)
    {
        const string S = LectorDePaquete.ReferenciasCruzadas;
        var origen = Numero(S, f, "numeroOrigen", string.Empty);
        var destino = Numero(S, f, "numeroDestino", string.Empty);
        var tipo = f.Valor("tipo");
        if (tipo is not (CatalogosDeAutomotriz.TipoEquivalente or CatalogosDeAutomotriz.TipoSustitucion))
        {
            Error(S, f, "tipo", ErroresAutomotriz.PaqueteValorNoValido, "Valores: equivalente, sustitucion.");
        }

        _ = Texto(S, f, "nota", 500, false);
        _ = Texto(S, f, "fuente", 200, true);
        if (origen is null || destino is null || tipo is not (CatalogosDeAutomotriz.TipoEquivalente or CatalogosDeAutomotriz.TipoSustitucion))
        {
            return null;
        }

        if (origen == destino)
        {
            Error(S, f, "numeroDestino", ErroresAutomotriz.PaqueteValorNoValido, "El origen y el destino no pueden ser el mismo número (BR-AUT-004).");
            return null;
        }

        if (tipo == CatalogosDeAutomotriz.TipoSustitucion)
        {
            if (Alcanza(grafo, destino, origen))
            {
                Error(S, f, "numeroDestino", ErroresAutomotriz.PaqueteCicloDeSustitucion, "Esta sustitución cierra un ciclo con otras del paquete (BR-AUT-004).");
            }

            if (!grafo.TryGetValue(origen, out var salidas))
            {
                grafo[origen] = salidas = [];
            }

            _ = salidas.Add(destino);
            return tipo + "|" + origen + "|" + destino;
        }

        return tipo + "|" + (string.CompareOrdinal(origen, destino) <= 0 ? origen + "|" + destino : destino + "|" + origen);
    }

    private static bool Alcanza(Dictionary<string, HashSet<string>> grafo, string desde, string hasta)
    {
        var pila = new Stack<string>([desde]);
        var vistos = new HashSet<string>();
        while (pila.Count > 0)
        {
            var n = pila.Pop();
            if (n == hasta)
            {
                return true;
            }

            if (vistos.Add(n) && grafo.TryGetValue(n, out var siguientes))
            {
                foreach (var s in siguientes)
                {
                    pila.Push(s);
                }
            }
        }

        return false;
    }

    private string Anio(string seccion, FilaDePaquete f)
    {
        var v = f.Valor("anio");
        if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var a) || a is < 1900 or > 2100)
        {
            Error(seccion, f, "anio", ErroresAutomotriz.PaqueteValorNoValido, "Debe ser un año entre 1900 y 2100.");
        }

        return v;
    }

    internal static bool? Booleano(string v) =>
        v.ToLowerInvariant() switch
        {
            "" or "true" or "1" or "si" or "sí" => true,
            "false" or "0" or "no" => false,
            _ => null,
        };

    private async Task<bool> ExisteAsync(string desdeDonde, CancellationToken ct, params (string, object?)[] p) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM " + desdeDonde.Replace("{V}", SqlDeAutomotriz.Visible("x"), StringComparison.Ordinal), ct, [.. p, ("@e", empresa)]) > 0;

    /// <summary>El tipo de parte visible con esa clave, el propio antes que el de la plataforma.</summary>
    private async Task<(bool Propio, bool Depende)?> TipoGuardadoAsync(string clave, CancellationToken ct)
    {
        var r = await sql.ListarAsync(
            "SELECT x.empresa_id IS NOT NULL, x.depende_de_motor FROM aut_tipo_parte x WHERE " + SqlDeAutomotriz.Visible("x") + " AND x.clave = @a ORDER BY (x.empresa_id IS NULL) LIMIT 1",
            l => (Entero(l, 0), Entero(l, 1)), ct, ("@a", clave), ("@e", empresa));
        return r.Count == 0 ? null : r[0];
    }

    /// <summary>El tipo guardado de la parte ya existente (la propia antes que la de la plataforma, como al aplicar); nulo si la parte no existe.</summary>
    private async Task<(string Clave, bool Propio, bool Depende, bool EsElDeLaFila)?> TipoDeParteGuardadaAsync(string normalizado, string marcaParte, string claveDeLaFila, CancellationToken ct)
    {
        var r = await sql.ListarAsync(
            "SELECT t.clave, t.empresa_id IS NOT NULL, t.depende_de_motor, t.clave = @a FROM aut_parte_referencia x JOIN aut_tipo_parte t ON t.id = x.tipo_parte_id WHERE "
            + SqlDeAutomotriz.Visible("x") + " AND x.numero_normalizado = @n AND x.marca_parte_clave = @m ORDER BY (x.empresa_id IS NULL), x.id LIMIT 1",
            l => (l.GetString(0), Entero(l, 1), Entero(l, 2), Entero(l, 3)), ct, ("@n", normalizado), ("@m", marcaParte), ("@a", claveDeLaFila), ("@e", empresa));
        return r.Count == 0 ? null : r[0];
    }

    private static bool Entero(System.Data.Common.DbDataReader l, int columna) => Convert.ToInt32(l.GetValue(columna), CultureInfo.InvariantCulture) != 0;
}

internal sealed record FilaVersionada(Guid Id, string Estado, int? Desde, int? Hasta, Guid? VersionId, string? Nota, string Fuente, bool Revisada, Guid? RevisadaPor, DateTimeOffset? RevisadaEn);

/// <summary>Aplica un paquete ya validado (en la transacción de la carga) y deshace o completa lo que dejó la carga al descartar o activar.</summary>
internal sealed class AplicadorDePaquete(ComandosSql sql, IGeneradorIdentificador identificadores, Carga carga, IConceptos conceptos)
{
    private static readonly (string Tabla, string Marca, bool Revision)[] Versionadas = [("aut_aplicacion", "aplicacion", true), ("aut_referencia_cruzada", "referencia", false)];

    private readonly Dictionary<string, Dictionary<string, int>> resumen = [];
    private readonly (string, object?)[] origen = Utiles.Origen(carga.Sesion, carga.Ahora);

    private Guid Empresa => carga.Sesion.EmpresaId;

    /// <summary>Orden en que se aplican las secciones: las que otras necesitan van antes (modelos de marcas, aplicaciones de partes y configuraciones).</summary>
    public static readonly string[] OrdenDeSecciones =
        [LectorDePaquete.Marcas, LectorDePaquete.Modelos, LectorDePaquete.Configuraciones, LectorDePaquete.TiposParte, LectorDePaquete.Partes, LectorDePaquete.Aplicaciones,
         LectorDePaquete.ReferenciasCruzadas, LectorDePaquete.Sinonimos, LectorDePaquete.Vinculos, LectorDePaquete.NumerosAlternos];

    public async Task<Dictionary<string, Dictionary<string, int>>> AplicarAsync(IReadOnlyList<SeccionDePaquete> secciones, CancellationToken ct)
    {
        var por = secciones.ToDictionary(s => s.Nombre, StringComparer.Ordinal);
        foreach (var s in secciones)
        {
            resumen[s.Nombre] = Cuentas();
        }

        foreach (var nombre in OrdenDeSecciones)
        {
            if (por.TryGetValue(nombre, out var s))
            {
                _ = await AplicarLoteAsync(s, true, ct);
            }
        }

        return resumen;
    }

    private static Dictionary<string, int> Cuentas() => new() { ["creados"] = 0, ["actualizados"] = 0, ["sinCambio"] = 0, ["retirados"] = 0 };

    /// <summary>
    /// Aplica una parte (o toda) de una sección. En la carga de segundo plano cada lote va en su propia transacción; <paramref name="ultimoDeSeccion"/> dispara lo que solo
    /// puede hacerse cuando ya se vio toda la sección: cerrar lo que el paquete ya no trae (aplicaciones y referencias). Devuelve las cuentas de este lote, no las acumuladas.
    /// Los tipos de parte se aplican siempre completos (el orden de la jerarquía cruza filas).
    /// </summary>
    public async Task<Dictionary<string, int>> AplicarLoteAsync(SeccionDePaquete s, bool ultimoDeSeccion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(s);
        _ = resumen.TryAdd(s.Nombre, Cuentas());

        switch (s.Nombre)
        {
            case LectorDePaquete.Marcas:
                foreach (var f in s.Filas)
                {
                    await SimpleAsync(s.Nombre, "aut_marca_vehiculo", "marca", "clave = @k", [("@k", f.Valor("clave"))], f.Valor("nombre"), "clave, nombre", "@k, @nm", ct);
                }

                break;
            case LectorDePaquete.Modelos:
                foreach (var f in s.Filas)
                {
                    var marca = await IdAsync("aut_marca_vehiculo x WHERE {V} AND x.clave = @k", ct, ("@k", f.Valor("marca")));
                    await SimpleAsync(s.Nombre, "aut_modelo_vehiculo", "modelo", "marca_id = @ma AND clave = @k", [("@ma", marca), ("@k", f.Valor("clave"))], f.Valor("nombre"), "marca_id, clave, nombre", "@ma, @k, @nm", ct);
                }

                break;
            case LectorDePaquete.Configuraciones:
                foreach (var f in s.Filas)
                {
                    await ConfiguracionAsync(f, ct);
                }

                break;
            case LectorDePaquete.TiposParte:
                await TiposAsync(s, ct);
                break;
            case LectorDePaquete.Partes:
                foreach (var f in s.Filas)
                {
                    await ParteAsync(f, ct);
                }

                break;
            case LectorDePaquete.Aplicaciones:
                foreach (var f in s.Filas)
                {
                    await AplicacionAsync(f, ct);
                }

                if (ultimoDeSeccion)
                {
                    resumen[s.Nombre]["retirados"] = await CerrarAsync(Versionadas[0], ct);
                }

                break;
            case LectorDePaquete.ReferenciasCruzadas:
                foreach (var f in s.Filas)
                {
                    await ReferenciaAsync(f, ct);
                }

                if (ultimoDeSeccion)
                {
                    resumen[s.Nombre]["retirados"] = await CerrarAsync(Versionadas[1], ct);
                }

                break;
            case LectorDePaquete.Sinonimos:
                foreach (var f in s.Filas)
                {
                    await SinonimoAsync(f, ct);
                }

                break;
            case LectorDePaquete.Vinculos:
                foreach (var f in s.Filas)
                {
                    await VinculoAsync(f, ct);
                }

                break;
            case LectorDePaquete.NumerosAlternos:
                foreach (var f in s.Filas)
                {
                    await AlternoAsync(f, ct);
                }

                break;
        }

        return new Dictionary<string, int>(resumen[s.Nombre]);
    }

    private void Contar(string seccion, string clave) => resumen[seccion][clave]++;

    // Vínculos, números alternos y sinónimos no se versionan: crear o dejar igual por su llave natural, y reactivar lo desactivado (la versión nueva no los retira).
    // DEC-213 (C-01): al cargar solo se cuentan y se guardan en aut_version_pendiente; activar los aplica (AplicarPendientesAsync) y descartar no los toca.
    private async Task<Guid> ConceptoAsync(string codigo, CancellationToken ct) =>
        (await conceptos.BuscarPorCodigoAsync(Empresa, codigo, ct))?.Id ?? throw new InvalidOperationException("El paquete validado trae un concepto que ya no existe.");

    private Task<Guid> ParteAsync(FilaDePaquete f, string columna, CancellationToken ct)
    {
        var marca = f.Valor("marcaParte");
        var normalizado = NormalizadorNumeroParte.Normalizar(f.Valor(columna), carga.Reglas.FirstOrDefault(r => r.MarcaParte == marca));
        return IdAsync("aut_parte_referencia x WHERE {V} AND x.numero_normalizado = @n AND x.marca_parte_clave = @m", ct, ("@n", normalizado), ("@m", marca));
    }

    private void Contar(string seccion, (Guid Id, bool Activo, string? Tipo) actual, string? tipoNuevo) =>
        Contar(seccion, actual == default ? "creados" : actual.Activo && (tipoNuevo is null || tipoNuevo == actual.Tipo) ? "sinCambio" : "actualizados");

    /// <summary>Guarda un cambio de lo no versionado para aplicarlo al activar (DEC-213, C-01). Un valor nulo no cambia el guardado.</summary>
    private Task<int> PendienteAsync(string tabla, Guid fila, CancellationToken ct, Guid? concepto = null, Guid? parte = null, Guid? tipo = null, Guid? padre = null,
        string? texto = null, string? normalizado = null, string? nivel = null, bool? depende = null, string? opcion = null) =>
        sql.EjecutarAsync(
            "INSERT INTO aut_version_pendiente (id, version_catalogo_id, tabla, fila_id, concepto_id, parte_referencia_id, tipo_parte_id, padre_id, texto, normalizado, nivel, depende_de_motor, tipo_opcion) "
            + "VALUES (@id, @v, @t, @f, @c, @p, @tp, @pa, @tx, @n, @nv, @d, @o)",
            ct, ("@id", identificadores.Nuevo()), ("@v", carga.Id), ("@t", tabla), ("@f", fila), ("@c", concepto), ("@p", parte), ("@tp", tipo), ("@pa", padre), ("@tx", texto), ("@n", normalizado),
            ("@nv", nivel), ("@d", depende), ("@o", opcion));

    private async Task VinculoAsync(FilaDePaquete f, CancellationToken ct)
    {
        var (concepto, parte, tipo) = (await ConceptoAsync(f.Valor("codigoConcepto"), ct), await ParteAsync(f, "numeroParte", ct), f.Valor("tipoOpcion"));
        var actual = (await sql.ListarAsync(
            "SELECT id, activo, tipo_opcion FROM aut_vinculo_concepto WHERE empresa_id = @e AND concepto_id = @c AND parte_referencia_id = @p", l => (l.GetGuid(0), l.GetInt32(1) != 0, (string?)l.GetString(2)), ct,
            ("@e", Empresa), ("@c", concepto), ("@p", parte))).Primero();
        Contar(LectorDePaquete.Vinculos, actual, tipo);
        _ = await PendienteAsync("vinculo", identificadores.Nuevo(), ct, concepto: concepto, parte: parte, opcion: tipo);
    }

    private async Task AlternoAsync(FilaDePaquete f, CancellationToken ct)
    {
        var concepto = await ConceptoAsync(f.Valor("codigoConcepto"), ct);
        var normalizado = NormalizadorNumeroParte.Normalizar(f.Valor("numero"));
        var actual = (await sql.ListarAsync(
            "SELECT id, activo FROM aut_numero_alterno WHERE empresa_id = @e AND concepto_id = @c AND numero_normalizado = @n", l => (l.GetGuid(0), l.GetInt32(1) != 0, (string?)null), ct,
            ("@e", Empresa), ("@c", concepto), ("@n", normalizado))).Primero();
        Contar(LectorDePaquete.NumerosAlternos, actual, null);
        _ = await PendienteAsync("alterno", identificadores.Nuevo(), ct, concepto: concepto, texto: f.Valor("numero"), normalizado: normalizado);
    }

    private async Task SinonimoAsync(FilaDePaquete f, CancellationToken ct)
    {
        var normalizado = NormalizadorNumeroParte.Normalizar(f.Valor("termino"));
        var esParte = f.Valor("numeroParte").Length > 0;
        var destino = esParte ? await ParteAsync(f, "numeroParte", ct) : await IdAsync("aut_tipo_parte x WHERE {V} AND x.clave = @k", ct, ("@k", f.Valor("tipoParte")));
        var actual = (await sql.ListarAsync(
            "SELECT id, activo FROM aut_sinonimo WHERE empresa_id = @e AND termino_normalizado = @t AND destino_clave = @d", l => (l.GetGuid(0), l.GetInt32(1) != 0, (string?)null), ct, ("@e", Empresa), ("@t", normalizado), ("@d", destino))).Primero();
        Contar(LectorDePaquete.Sinonimos, actual, null);
        _ = await PendienteAsync("sinonimo", identificadores.Nuevo(), ct, parte: esParte ? destino : null, tipo: esParte ? null : destino, texto: f.Valor("termino"), normalizado: normalizado);
    }

    private static string? Vacio(string v) => v.Length == 0 ? null : v;

    private async Task<Guid> IdAsync(string desdeDonde, CancellationToken ct, params (string, object?)[] p)
    {
        var r = await sql.ListarAsync(
            "SELECT x.id FROM " + desdeDonde.Replace("{V}", SqlDeAutomotriz.Visible("x"), StringComparison.Ordinal) + " ORDER BY (x.empresa_id IS NULL), x.id LIMIT 1", l => l.GetGuid(0), ct, [.. p, ("@e", Empresa)]);
        return r.Count > 0 ? r[0] : throw new InvalidOperationException("El paquete validado trae una referencia que ya no existe.");
    }

    /// <summary>Marca, modelo: crea la fila de la empresa si no existe (ni propia ni de la plataforma); el nombre nuevo de la propia se aplica al activar (DEC-213).</summary>
    private async Task SimpleAsync(string seccion, string tabla, string pendiente, string llave, (string, object?)[] llaveParametros, string nombre, string columnas, string valores, CancellationToken ct)
    {
        var actual = (await sql.ListarAsync(
            $"SELECT x.id, x.nombre, x.empresa_id FROM {tabla} x WHERE {SqlDeAutomotriz.Visible("x")} AND x.{llave.Replace(" AND ", " AND x.", StringComparison.Ordinal)} ORDER BY (x.empresa_id IS NULL) LIMIT 1",
            l => (l.GetGuid(0), l.GetString(1), Lectura.GuidONulo(l, 2)), ct, [.. llaveParametros, ("@e", Empresa)])).Primero();
        if (actual == default)
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO {tabla} (id, empresa_id, {columnas}, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, {valores}, {Utiles.ValoresDeCreacion})", ct,
                origen.Con([.. llaveParametros, ("@id", identificadores.Nuevo()), ("@e", Empresa), ("@nm", nombre)]));
            Contar(seccion, "creados");
        }
        else if (actual.Item3 is not null && actual.Item2 != nombre)
        {
            _ = await PendienteAsync(pendiente, actual.Item1, ct, texto: nombre);
            Contar(seccion, "actualizados");
        }
        else
        {
            Contar(seccion, "sinCambio");
        }
    }

    private async Task ConfiguracionAsync(FilaDePaquete f, CancellationToken ct)
    {
        var modelo = await IdAsync("aut_modelo_vehiculo x JOIN aut_marca_vehiculo a ON a.id = x.marca_id WHERE {V} AND a.clave = @a AND x.clave = @b", ct, ("@a", f.Valor("marca")), ("@b", f.Valor("modelo")));
        var motor = Vacio(f.Valor("motor"));
        var region = f.Valor("region").Length == 0 ? "MX" : f.Valor("region");
        var anio = int.Parse(f.Valor("anio"), CultureInfo.InvariantCulture);
        var existe = (await sql.ListarAsync(
            $"SELECT x.id FROM aut_configuracion x WHERE {SqlDeAutomotriz.Visible("x")} AND x.modelo_id = @m AND x.anio = @an AND x.motor_clave = @mt AND x.region = @r LIMIT 1", l => l.GetGuid(0), ct,
            ("@e", Empresa), ("@m", modelo), ("@an", anio), ("@mt", motor ?? string.Empty), ("@r", region))).Count > 0;
        if (existe)
        {
            Contar(LectorDePaquete.Configuraciones, "sinCambio");
            return;
        }

        _ = await sql.EjecutarAsync(
            $"INSERT INTO aut_configuracion (id, empresa_id, modelo_id, anio, motor, region, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @m, @an, @mt, @r, {Utiles.ValoresDeCreacion})", ct,
            origen.Con(("@id", identificadores.Nuevo()), ("@e", Empresa), ("@m", modelo), ("@an", anio), ("@mt", motor), ("@r", region)));
        Contar(LectorDePaquete.Configuraciones, "creados");
    }

    /// <summary>
    /// Tipos de parte: el nuevo se crea al cargar (con su padre), porque las partes y aplicaciones de la versión lo referencian. El cambio de uno propio (nombre, nivel,
    /// padre, depende del motor) se aplica al activar, y un «dependeDeMotor» o un «padre» vacíos no cambian lo guardado (DEC-213, C-01).
    /// </summary>
    private async Task TiposAsync(SeccionDePaquete s, CancellationToken ct)
    {
        var creados = new List<FilaDePaquete>();
        var propios = new List<(FilaDePaquete Fila, Guid Id, string Nombre, string Nivel, bool Depende, Guid? Padre)>();
        foreach (var f in s.Filas)
        {
            var actual = (await sql.ListarAsync(
                $"SELECT x.id, x.nombre, x.nivel, x.depende_de_motor, x.empresa_id, x.padre_id FROM aut_tipo_parte x WHERE {SqlDeAutomotriz.Visible("x")} AND x.clave = @k ORDER BY (x.empresa_id IS NULL) LIMIT 1",
                l => (Id: l.GetGuid(0), Nombre: l.GetString(1), Nivel: l.GetString(2), Depende: l.GetInt32(3) != 0, Propia: !l.IsDBNull(4), Padre: Lectura.GuidONulo(l, 5)), ct, ("@e", Empresa), ("@k", f.Valor("clave")))).Primero();
            if (actual == default)
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO aut_tipo_parte (id, empresa_id, clave, nombre, nivel, depende_de_motor, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @k, @nm, @nv, @d, {Utiles.ValoresDeCreacion})", ct,
                    origen.Con(("@id", identificadores.Nuevo()), ("@e", Empresa), ("@k", f.Valor("clave")), ("@nm", f.Valor("nombre")), ("@nv", f.Valor("nivel")), ("@d", ValidadorDePaquete.Booleano(f.Valor("dependeDeMotor")) ?? true)));
                Contar(s.Nombre, "creados");
                creados.Add(f);
            }
            else if (actual.Propia)
            {
                propios.Add((f, actual.Id, actual.Nombre, actual.Nivel, actual.Depende, actual.Padre));
            }
            else
            {
                Contar(s.Nombre, "sinCambio");
            }
        }

        foreach (var f in creados.Where(f => f.Valor("padre").Length > 0))
        {
            var padre = await IdAsync("aut_tipo_parte x WHERE {V} AND x.clave = @k", ct, ("@k", f.Valor("padre")));
            _ = await sql.EjecutarAsync("UPDATE aut_tipo_parte SET padre_id = @p WHERE empresa_id = @e AND clave = @k", ct, ("@p", padre), ("@e", Empresa), ("@k", f.Valor("clave")));
        }

        // Los propios van al final: su padre puede ser un tipo nuevo que viene más abajo en el archivo.
        foreach (var (f, id, nombre, nivel, dependeActual, padreActual) in propios)
        {
            var depende = ValidadorDePaquete.Booleano(f.Valor("dependeDeMotor"));
            var vacio = f.Valor("dependeDeMotor").Length == 0;
            var padre = f.Valor("padre").Length == 0 ? (Guid?)null : await IdAsync("aut_tipo_parte x WHERE {V} AND x.clave = @k", ct, ("@k", f.Valor("padre")));
            if (nombre != f.Valor("nombre") || nivel != f.Valor("nivel") || (!vacio && dependeActual != depende) || (padre is not null && padre != padreActual))
            {
                _ = await PendienteAsync("tipoParte", id, ct, padre: padre, texto: f.Valor("nombre"), nivel: f.Valor("nivel"), depende: vacio ? null : depende);
                Contar(s.Nombre, "actualizados");
            }
            else
            {
                Contar(s.Nombre, "sinCambio");
            }
        }
    }

    private async Task ParteAsync(FilaDePaquete f, CancellationToken ct)
    {
        var marca = f.Valor("marcaParte");
        var normalizado = NormalizadorNumeroParte.Normalizar(f.Valor("numero"), carga.Reglas.FirstOrDefault(r => r.MarcaParte == marca));
        var tipo = await IdAsync("aut_tipo_parte x WHERE {V} AND x.clave = @k", ct, ("@k", f.Valor("tipoParte")));
        var descripcion = Vacio(f.Valor("descripcion"));
        var actual = (await sql.ListarAsync(
            $"SELECT x.id, x.descripcion, x.empresa_id FROM aut_parte_referencia x WHERE {SqlDeAutomotriz.Visible("x")} AND x.numero_normalizado = @n AND x.marca_parte_clave = @m ORDER BY (x.empresa_id IS NULL) LIMIT 1",
            l => (Id: l.GetGuid(0), Descripcion: Lectura.TextoONulo(l, 1), Propia: !l.IsDBNull(2)), ct, ("@e", Empresa), ("@n", normalizado), ("@m", marca))).Primero();
        if (actual == default)
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO aut_parte_referencia (id, empresa_id, numero, numero_normalizado, marca_parte, descripcion, tipo_parte_id, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @nu, @n, @m, @d, @t, {Utiles.ValoresDeCreacion})", ct,
                origen.Con(("@id", identificadores.Nuevo()), ("@e", Empresa), ("@nu", f.Valor("numero")), ("@n", normalizado), ("@m", Vacio(marca)), ("@d", descripcion), ("@t", tipo)));
            Contar(LectorDePaquete.Partes, "creados");
        }
        else if (actual.Propia && descripcion is not null && actual.Descripcion != descripcion)
        {
            // DEC-213 (C-01): la descripción nueva se aplica al activar; una vacía no borra la que había.
            _ = await PendienteAsync("parte", actual.Id, ct, texto: descripcion);
            Contar(LectorDePaquete.Partes, "actualizados");
        }
        else
        {
            Contar(LectorDePaquete.Partes, "sinCambio");
        }
    }

    private async Task AplicacionAsync(FilaDePaquete f, CancellationToken ct)
    {
        var marcaParte = f.Valor("marcaParte");
        var normalizado = NormalizadorNumeroParte.Normalizar(f.Valor("numeroParte"), carga.Reglas.FirstOrDefault(r => r.MarcaParte == marcaParte));
        var parte = await IdAsync("aut_parte_referencia x WHERE {V} AND x.numero_normalizado = @n AND x.marca_parte_clave = @m", ct, ("@n", normalizado), ("@m", marcaParte));
        var config = await IdAsync(
            "aut_configuracion x JOIN aut_modelo_vehiculo m ON m.id = x.modelo_id JOIN aut_marca_vehiculo a ON a.id = m.marca_id WHERE {V} AND a.clave = @a AND m.clave = @b AND x.anio = @c AND x.motor_clave = @d AND x.region = @r",
            ct, ("@a", f.Valor("marca")), ("@b", f.Valor("modelo")), ("@c", int.Parse(f.Valor("anio"), CultureInfo.InvariantCulture)), ("@d", f.Valor("motor")), ("@r", f.Valor("region").Length == 0 ? "MX" : f.Valor("region")));
        var (posicion, lado, nota, fuente) = (f.Valor("posicion"), f.Valor("lado"), Vacio(f.Valor("nota")), f.Valor("fuente"));
        var existente = (await sql.ListarAsync(
            "SELECT id, estado, version_desde, version_hasta, version_catalogo_id, nota, fuente, revisada, revisada_por, revisada_en FROM aut_aplicacion WHERE empresa_id = @e AND parte_referencia_id = @p AND configuracion_id = @c AND posicion = @po AND lado = @la",
            Fila, ct, ("@e", Empresa), ("@p", parte), ("@c", config), ("@po", posicion), ("@la", lado))).Primero();
        await VersionadaAsync(
            Versionadas[0], LectorDePaquete.Aplicaciones, existente, nota, fuente,
            async () =>
            {
                var id = identificadores.Nuevo();
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO aut_aplicacion (id, empresa_id, parte_referencia_id, configuracion_id, tipo_parte_id, posicion, lado, nota, fuente, estado, version_catalogo_id, version_desde, {Utiles.ColumnasDeCreacion}) "
                    + $"VALUES (@id, @e, @p, @c, (SELECT tipo_parte_id FROM aut_parte_referencia WHERE id = @p), @po, @la, @nt, @fu, 'vigente', @v, @n, {Utiles.ValoresDeCreacion})",
                    ct, origen.Con(("@id", id), ("@e", Empresa), ("@p", parte), ("@c", config), ("@po", posicion), ("@la", lado), ("@nt", nota), ("@fu", fuente), ("@v", carga.Id), ("@n", carga.Numero)));
                return id;
            },
            ct);
    }

    private async Task ReferenciaAsync(FilaDePaquete f, CancellationToken ct)
    {
        var (o, d) = (NormalizadorNumeroParte.Normalizar(f.Valor("numeroOrigen")), NormalizadorNumeroParte.Normalizar(f.Valor("numeroDestino")));
        var tipo = f.Valor("tipo");
        var (a, b) = tipo == CatalogosDeAutomotriz.TipoEquivalente && string.CompareOrdinal(o, d) > 0 ? (d, o) : (o, d);
        var (nota, fuente) = (Vacio(f.Valor("nota")), f.Valor("fuente"));
        var existente = (await sql.ListarAsync(
            "SELECT id, estado, version_desde, version_hasta, version_catalogo_id, nota, fuente, 0, NULL, NULL FROM aut_referencia_cruzada WHERE empresa_id = @e AND tipo = @t AND extremo_a = @a AND extremo_b = @b",
            Fila, ct, ("@e", Empresa), ("@t", tipo), ("@a", a), ("@b", b))).Primero();
        await VersionadaAsync(
            Versionadas[1], LectorDePaquete.ReferenciasCruzadas, existente, nota, fuente,
            async () =>
            {
                var id = identificadores.Nuevo();
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO aut_referencia_cruzada (id, empresa_id, numero_origen, numero_origen_normalizado, numero_destino, numero_destino_normalizado, tipo, direccion, nota, fuente, estado, version_catalogo_id, version_desde, {Utiles.ColumnasDeCreacion}) "
                    + $"VALUES (@id, @e, @no, @non, @nd, @ndn, @t, @di, @nt, @fu, 'vigente', @v, @n, {Utiles.ValoresDeCreacion})",
                    ct, origen.Con(
                        ("@id", id), ("@e", Empresa), ("@no", f.Valor("numeroOrigen")), ("@non", o), ("@nd", f.Valor("numeroDestino")), ("@ndn", d), ("@t", tipo),
                        ("@di", tipo == CatalogosDeAutomotriz.TipoEquivalente ? CatalogosDeAutomotriz.DireccionBidireccional : CatalogosDeAutomotriz.DireccionOrigenADestino), ("@nt", nota), ("@fu", fuente), ("@v", carga.Id), ("@n", carga.Numero)));
                return id;
            },
            ct);
    }

    private static FilaVersionada Fila(System.Data.Common.DbDataReader l) =>
        new(
            l.GetGuid(0), l.GetString(1), Lectura.EnteroONulo(l, 2), Lectura.EnteroONulo(l, 3), Lectura.GuidONulo(l, 4), Lectura.TextoONulo(l, 5), l.GetString(6),
            Convert.ToInt32(l.GetValue(7), CultureInfo.InvariantCulture) != 0, Lectura.GuidONulo(l, 8), Lectura.FechaONula(l, 9));

    /// <summary>La regla del rango (DEC-123) para una fila del paquete frente a lo que ya hay con su llave natural.</summary>
    private async Task VersionadaAsync(
        (string Tabla, string Marca, bool Revision) t, string seccion, FilaVersionada? existente, string? nota, string fuente, Func<Task<Guid>> insertar, CancellationToken ct)
    {
        if (existente is null)
        {
            await MarcarAsync(t.Marca, await insertar(), "creada", null, null, null, ct);
            Contar(seccion, "creados");
            return;
        }

        if (existente.Desde is null)
        {
            Contar(seccion, "sinCambio");
            return;
        }

        var igual = (existente.Nota ?? string.Empty) == (nota ?? string.Empty) && existente.Fuente == fuente;
        if (existente.Estado == CatalogosDeAutomotriz.Vigente && existente.Hasta is null)
        {
            if (igual)
            {
                await MarcarAsync(t.Marca, existente.Id, "sinCambio", null, null, null, ct);
                Contar(seccion, "sinCambio");
            }
            else
            {
                await MarcarAsync(t.Marca, existente.Id, "actualizada", null, nota, fuente, ct);
                Contar(seccion, "actualizados");
            }

            return;
        }

        await MarcarAsync(t.Marca, existente.Id, "reabierta", existente, null, null, ct);
        var conserva = t.Revision && igual && existente.Revisada;
        var revision = t.Revision ? "revisada = @rv, revisada_por = @rp, revisada_en = @re, " : string.Empty;
        (string, object?)[] extra = t.Revision ? [("@rv", conserva), ("@rp", conserva ? existente.RevisadaPor : null), ("@re", conserva ? existente.RevisadaEn : null)] : [];
        _ = await sql.EjecutarAsync(
            $"UPDATE {t.Tabla} SET estado = 'vigente', version_desde = @n, version_hasta = NULL, version_catalogo_id = @v, nota = @nt, fuente = @fu, {revision}{Utiles.AsignacionDeCambio} WHERE id = @id", ct,
            origen.Con([.. extra, ("@n", carga.Numero), ("@v", carga.Id), ("@nt", nota), ("@fu", fuente), ("@id", existente.Id)]));
        Contar(seccion, "actualizados");
    }

    private async Task MarcarAsync(string tabla, Guid fila, string accion, FilaVersionada? previa, string? nuevaNota, string? nuevaFuente, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "INSERT INTO aut_version_marca (id, version_catalogo_id, tabla, fila_id, accion, prev_estado, prev_version_catalogo_id, prev_desde, prev_hasta, prev_nota, prev_fuente, prev_revisada, prev_revisada_por, prev_revisada_en, nueva_nota, nueva_fuente) "
            + "VALUES (@id, @v, @t, @f, @a, @pe, @pv, @pd, @ph, @pn, @pf, @pr, @prp, @pre, @nn, @nf)",
            ct, ("@id", identificadores.Nuevo()), ("@v", carga.Id), ("@t", tabla), ("@f", fila), ("@a", accion), ("@pe", previa?.Estado), ("@pv", previa?.VersionId), ("@pd", previa?.Desde), ("@ph", previa?.Hasta),
            ("@pn", previa?.Nota), ("@pf", previa?.Fuente), ("@pr", previa?.Revisada), ("@prp", previa?.RevisadaPor), ("@pre", previa?.RevisadaEn), ("@nn", nuevaNota), ("@nf", nuevaFuente));
    }

    /// <summary>Lo que la versión nueva ya no trae recibe <c>hasta</c> = N: sigue siendo efectivo mientras la activa sea una anterior. Lo manual no se toca.</summary>
    private async Task<int> CerrarAsync((string Tabla, string Marca, bool Revision) t, CancellationToken ct)
    {
        var candidatas = $"x.empresa_id = @e AND x.version_desde IS NOT NULL AND x.estado = 'vigente' AND x.version_hasta IS NULL AND NOT EXISTS (SELECT 1 FROM aut_version_marca m WHERE m.version_catalogo_id = @v AND m.tabla = '{t.Marca}' AND m.fila_id = x.id)";
        _ = await sql.EjecutarAsync(
            "INSERT INTO aut_version_marca (id, version_catalogo_id, tabla, fila_id, accion, prev_estado, prev_version_catalogo_id, prev_desde, prev_hasta) "
            + $"SELECT UUID_TO_BIN(UUID()), @v, '{t.Marca}', x.id, 'cerrada', x.estado, x.version_catalogo_id, x.version_desde, x.version_hasta FROM {t.Tabla} x WHERE {candidatas}", ct, ("@v", carga.Id), ("@e", Empresa));
        return await sql.EjecutarAsync(
            $"UPDATE {t.Tabla} x JOIN aut_version_marca m ON m.fila_id = x.id AND m.version_catalogo_id = @v AND m.tabla = '{t.Marca}' AND m.accion = 'cerrada' SET x.version_hasta = @n, x.actualizado_en = @ahora, x.actualizado_por = @u, x.version = x.version + 1",
            ct, origen.Con(("@v", carga.Id), ("@n", carga.Numero)));
    }

    /// <summary>Al activar: los cambios de contenido de filas ya visibles se aplican ahora, juntos, y quien los hizo pierde la revisión.</summary>
    public static async Task AplicarCambiosDeContenidoAsync(ComandosSql sql, Guid versionId, (string, object?)[] origen, CancellationToken ct)
    {
        foreach (var t in Versionadas)
        {
            var revision = t.Revision ? ", x.revisada = 0, x.revisada_por = NULL, x.revisada_en = NULL" : string.Empty;
            _ = await sql.EjecutarAsync(
                $"UPDATE {t.Tabla} x JOIN aut_version_marca m ON m.fila_id = x.id AND m.version_catalogo_id = @v AND m.tabla = '{t.Marca}' AND m.accion = 'actualizada' "
                + $"SET x.nota = m.nueva_nota, x.fuente = m.nueva_fuente{revision}, x.actualizado_en = @ahora, x.actualizado_por = @u, x.version = x.version + 1", ct, origen.Con(("@v", versionId)));
        }
    }

    /// <summary>
    /// Al activar (DEC-213, C-01): lo no versionado que la carga guardó en <c>aut_version_pendiente</c>. Nombres, tipo de parte y descripción cambian la fila propia
    /// (un campo nulo no cambia nada); vínculos, alternos y sinónimos reactivan y ajustan el que ya existe por su llave natural, o se crean. Todo con la empresa de la sesión.
    /// </summary>
    public static async Task AplicarPendientesAsync(ComandosSql sql, Guid versionId, Guid empresa, (string, object?)[] origen, CancellationToken ct)
    {
        var p = origen.Con(("@v", versionId), ("@e", empresa));
        const string Cambio = "x.actualizado_en = @ahora, x.actualizado_por = @u, x.version = x.version + 1";
        static string Union(string pendiente, string llave = "p.fila_id = x.id") => $" x JOIN aut_version_pendiente p ON p.version_catalogo_id = @v AND p.tabla = '{pendiente}' AND {llave} SET ";

        _ = await sql.EjecutarAsync("UPDATE aut_marca_vehiculo" + Union("marca") + $"x.nombre = p.texto, {Cambio} WHERE x.empresa_id = @e", ct, p);
        _ = await sql.EjecutarAsync("UPDATE aut_modelo_vehiculo" + Union("modelo") + $"x.nombre = p.texto, {Cambio} WHERE x.empresa_id = @e", ct, p);
        _ = await sql.EjecutarAsync(
            "UPDATE aut_tipo_parte" + Union("tipoParte")
            + $"x.nombre = IFNULL(p.texto, x.nombre), x.nivel = IFNULL(p.nivel, x.nivel), x.depende_de_motor = IFNULL(p.depende_de_motor, x.depende_de_motor), x.padre_id = IFNULL(p.padre_id, x.padre_id), {Cambio} WHERE x.empresa_id = @e",
            ct, p);
        _ = await sql.EjecutarAsync("UPDATE aut_parte_referencia" + Union("parte") + $"x.descripcion = IFNULL(p.texto, x.descripcion), {Cambio} WHERE x.empresa_id = @e", ct, p);

        _ = await sql.EjecutarAsync(
            "UPDATE aut_vinculo_concepto" + Union("vinculo", "p.concepto_id = x.concepto_id AND p.parte_referencia_id = x.parte_referencia_id")
            + $"x.activo = 1, x.tipo_opcion = p.tipo_opcion, {Cambio} WHERE x.empresa_id = @e AND (x.activo = 0 OR x.tipo_opcion <> p.tipo_opcion)", ct, p);
        _ = await sql.EjecutarAsync(
            $"INSERT INTO aut_vinculo_concepto (id, empresa_id, concepto_id, parte_referencia_id, tipo_opcion, activo, {Utiles.ColumnasDeCreacion}) "
            + $"SELECT p.fila_id, @e, p.concepto_id, p.parte_referencia_id, p.tipo_opcion, 1, {Utiles.ValoresDeCreacion} FROM aut_version_pendiente p WHERE p.version_catalogo_id = @v AND p.tabla = 'vinculo' "
            + "AND NOT EXISTS (SELECT 1 FROM aut_vinculo_concepto x WHERE x.empresa_id = @e AND x.concepto_id = p.concepto_id AND x.parte_referencia_id = p.parte_referencia_id)", ct, p);

        _ = await sql.EjecutarAsync(
            "UPDATE aut_numero_alterno" + Union("alterno", "p.concepto_id = x.concepto_id AND p.normalizado = x.numero_normalizado") + $"x.activo = 1, {Cambio} WHERE x.empresa_id = @e AND x.activo = 0", ct, p);
        _ = await sql.EjecutarAsync(
            $"INSERT INTO aut_numero_alterno (id, empresa_id, concepto_id, numero, numero_normalizado, activo, {Utiles.ColumnasDeCreacion}) "
            + $"SELECT p.fila_id, @e, p.concepto_id, p.texto, p.normalizado, 1, {Utiles.ValoresDeCreacion} FROM aut_version_pendiente p WHERE p.version_catalogo_id = @v AND p.tabla = 'alterno' "
            + "AND NOT EXISTS (SELECT 1 FROM aut_numero_alterno x WHERE x.empresa_id = @e AND x.concepto_id = p.concepto_id AND x.numero_normalizado = p.normalizado)", ct, p);

        const string Sinonimo = "p.normalizado = x.termino_normalizado AND IFNULL(p.tipo_parte_id, p.parte_referencia_id) = x.destino_clave";
        _ = await sql.EjecutarAsync("UPDATE aut_sinonimo" + Union("sinonimo", Sinonimo) + $"x.activo = 1, {Cambio} WHERE x.empresa_id = @e AND x.activo = 0", ct, p);
        _ = await sql.EjecutarAsync(
            $"INSERT INTO aut_sinonimo (id, empresa_id, termino, termino_normalizado, tipo_parte_id, parte_referencia_id, activo, {Utiles.ColumnasDeCreacion}) "
            + $"SELECT p.fila_id, @e, p.texto, p.normalizado, p.tipo_parte_id, p.parte_referencia_id, 1, {Utiles.ValoresDeCreacion} FROM aut_version_pendiente p WHERE p.version_catalogo_id = @v AND p.tabla = 'sinonimo' "
            + $"AND NOT EXISTS (SELECT 1 FROM aut_sinonimo x WHERE x.empresa_id = @e AND {Sinonimo})", ct, p);
    }

    /// <summary>Descartar: lo que la versión creó queda retirado y lo que cerró o reabrió vuelve a su estado anterior. No se borra nada.</summary>
    public static async Task DeshacerAsync(ComandosSql sql, Guid versionId, (string, object?)[] origen, CancellationToken ct)
    {
        foreach (var t in Versionadas)
        {
            var union = $"UPDATE {t.Tabla} x JOIN aut_version_marca m ON m.fila_id = x.id AND m.version_catalogo_id = @v AND m.tabla = '{t.Marca}'";
            const string Cambio = "x.actualizado_en = @ahora, x.actualizado_por = @u, x.version = x.version + 1";
            var revision = t.Revision ? ", x.revisada = m.prev_revisada, x.revisada_por = m.prev_revisada_por, x.revisada_en = m.prev_revisada_en" : string.Empty;
            var p = origen.Con(("@v", versionId));
            _ = await sql.EjecutarAsync($"{union} AND m.accion = 'creada' SET x.estado = 'retirada', {Cambio}", ct, p);
            _ = await sql.EjecutarAsync($"{union} AND m.accion = 'cerrada' SET x.version_hasta = m.prev_hasta, {Cambio}", ct, p);
            _ = await sql.EjecutarAsync(
                $"{union} AND m.accion = 'reabierta' SET x.estado = m.prev_estado, x.version_desde = m.prev_desde, x.version_hasta = m.prev_hasta, x.version_catalogo_id = m.prev_version_catalogo_id, x.nota = m.prev_nota, x.fuente = m.prev_fuente{revision}, {Cambio}",
                ct, p);
        }
    }
}
