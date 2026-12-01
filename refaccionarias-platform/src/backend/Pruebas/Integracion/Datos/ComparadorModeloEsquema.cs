using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// Compara el modelo de un contexto de datos con el esquema que dejan los guiones SQL (ADR-014 D2). Reutilizable: cada
/// módulo que agregue un contexto agrega una prueba que lo llame con su prefijo. Devuelve las diferencias, una por línea;
/// vacío si coinciden. Compara tablas, columnas (nombre, tipo, nulabilidad), llave primaria, índices (nombre, columnas,
/// unicidad), llaves foráneas y restricciones de verificación (por nombre).
/// </summary>
public static class ComparadorModeloEsquema
{
    /// <param name="contexto">Contexto cuyo modelo se compara.</param>
    /// <param name="conexion">Conexión abierta a la base migrada.</param>
    /// <param name="prefijoModulo">Prefijo de tablas del módulo, por ejemplo <c>core_</c>.</param>
    /// <param name="tablasDeControl">Tablas del prefijo que no son del modelo (la de control del ejecutor).</param>
    public static async Task<IReadOnlyList<string>> CompararAsync(
        DbContext contexto, DbConnection conexion, string prefijoModulo, params string[] tablasDeControl)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(conexion);
        var diferencias = new List<string>();
        var modelo = contexto.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        var tablasEnBase = (await Leer(conexion, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'"))
            .Select(f => f[0]).Where(t => t.StartsWith(prefijoModulo, StringComparison.Ordinal) && !tablasDeControl.Contains(t)).ToHashSet();
        // Las tablas de otro módulo que el modelo mapea solo como destino de una llave foránea no se comparan aquí.
        var tablasEnModelo = modelo.Tables.Select(t => t.Name).Where(t => t.StartsWith(prefijoModulo, StringComparison.Ordinal)).ToHashSet();
        diferencias.AddRange(tablasEnModelo.Except(tablasEnBase).Select(t => $"Tabla {t}: está en el modelo y no en la base."));
        diferencias.AddRange(tablasEnBase.Except(tablasEnModelo).Select(t => $"Tabla {t}: está en la base y no en el modelo."));

        foreach (var tabla in modelo.Tables.Where(t => tablasEnBase.Contains(t.Name) && tablasEnModelo.Contains(t.Name)))
        {
            await CompararTablaAsync(tabla, conexion, diferencias);
        }

        return diferencias;
    }

    private static async Task CompararTablaAsync(ITable tabla, DbConnection conexion, List<string> diferencias)
    {
        var t = tabla.Name;

        var columnas = (await Leer(
            conexion,
            "SELECT column_name, column_type, is_nullable FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = @t",
            ("@t", t))).ToDictionary(f => f[0], f => (Tipo: f[1].ToLowerInvariant(), Nulo: f[2] == "YES"));
        foreach (var c in tabla.Columns)
        {
            if (!columnas.TryGetValue(c.Name, out var real))
            {
                diferencias.Add($"Columna {t}.{c.Name}: está en el modelo y no en la base.");
                continue;
            }

            if (!string.Equals(c.StoreType, real.Tipo, StringComparison.OrdinalIgnoreCase))
            {
                diferencias.Add($"Columna {t}.{c.Name}: el modelo dice {c.StoreType} y la base {real.Tipo}.");
            }

            if (c.IsNullable != real.Nulo)
            {
                diferencias.Add($"Columna {t}.{c.Name}: el modelo dice {(c.IsNullable ? "acepta nulos" : "no acepta nulos")} y la base lo contrario.");
            }
        }

        diferencias.AddRange(columnas.Keys.Except(tabla.Columns.Select(c => c.Name)).Select(c => $"Columna {t}.{c}: está en la base y no en el modelo."));

        var indices = (await Leer(
            conexion,
            "SELECT index_name, non_unique, column_name FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = @t ORDER BY index_name, seq_in_index",
            ("@t", t))).GroupBy(f => f[0]).ToDictionary(g => g.Key, g => (Unico: g.First()[1] == "0", Columnas: g.Select(f => f[2]).ToList()));
        var enModelo = new Dictionary<string, (bool Unico, List<string> Columnas)>();
        if (tabla.PrimaryKey is { } pk)
        {
            enModelo["PRIMARY"] = (true, [.. pk.Columns.Select(c => c.Name)]);
        }

        foreach (var i in tabla.Indexes)
        {
            enModelo[i.Name] = (i.IsUnique, [.. i.Columns.Select(c => c.Name)]);
        }

        foreach (var uc in tabla.UniqueConstraints.Where(u => u != tabla.PrimaryKey))
        {
            enModelo[uc.Name] = (true, [.. uc.Columns.Select(c => c.Name)]);
        }

        foreach (var (nombre, esperado) in enModelo)
        {
            if (!indices.TryGetValue(nombre, out var real))
            {
                diferencias.Add($"Índice {t}.{nombre}: está en el modelo y no en la base.");
            }
            else if (real.Unico != esperado.Unico || !real.Columnas.SequenceEqual(esperado.Columnas))
            {
                diferencias.Add($"Índice {t}.{nombre}: el modelo dice {Describir(esperado)} y la base {Describir(real)}.");
            }
        }

        // Los índices de apoyo de las llaves foráneas que MySQL crea solo no vienen del modelo: se juzgan por las llaves.
        var llaves = (await Leer(
            conexion,
            "SELECT constraint_name, column_name, referenced_table_name, referenced_column_name FROM information_schema.key_column_usage " +
            "WHERE table_schema = DATABASE() AND table_name = @t AND referenced_table_name IS NOT NULL ORDER BY constraint_name, ordinal_position",
            ("@t", t))).GroupBy(f => f[0]).ToDictionary(g => g.Key, g => (Tabla: g.First()[2], Columnas: g.Select(f => f[1]).ToList(), Destino: g.Select(f => f[3]).ToList()));
        foreach (var fk in tabla.ForeignKeyConstraints)
        {
            if (!llaves.TryGetValue(fk.Name, out var real))
            {
                diferencias.Add($"Llave foránea {t}.{fk.Name}: está en el modelo y no en la base.");
            }
            else if (real.Tabla != fk.PrincipalTable.Name
                || !real.Columnas.SequenceEqual(fk.Columns.Select(c => c.Name))
                || !real.Destino.SequenceEqual(fk.PrincipalColumns.Select(c => c.Name)))
            {
                diferencias.Add($"Llave foránea {t}.{fk.Name}: no apunta a lo mismo en el modelo y en la base.");
            }
        }

        diferencias.AddRange(llaves.Keys.Except(tabla.ForeignKeyConstraints.Select(f => f.Name)).Select(f => $"Llave foránea {t}.{f}: está en la base y no en el modelo."));

        var verificaciones = (await Leer(
            conexion,
            "SELECT constraint_name FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND table_name = @t AND constraint_type = 'CHECK'",
            ("@t", t))).Select(f => f[0]).ToHashSet();
        var verificacionesModelo = tabla.CheckConstraints.Select(c => c.Name).ToHashSet();
        diferencias.AddRange(verificacionesModelo.Except(verificaciones).Select(c => $"Restricción {t}.{c}: está en el modelo y no en la base."));
        diferencias.AddRange(verificaciones.Except(verificacionesModelo).Select(c => $"Restricción {t}.{c}: está en la base y no en el modelo."));
    }

    private static string Describir((bool Unico, List<string> Columnas) indice) =>
        $"{(indice.Unico ? "único" : "no único")} ({string.Join(", ", indice.Columnas)})";

    private static async Task<List<string[]>> Leer(DbConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
        {
            var parametro = comando.CreateParameter();
            parametro.ParameterName = nombre;
            parametro.Value = valor;
            comando.Parameters.Add(parametro);
        }

        var filas = new List<string[]>();
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add([.. Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture) ?? string.Empty)]);
        }

        return filas;
    }
}
