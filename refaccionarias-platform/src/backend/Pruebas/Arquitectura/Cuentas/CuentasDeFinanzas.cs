using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Finanzas (fin): lo que declara el módulo para las pruebas que cuentan (IT-037, IT-043).</summary>
public sealed record CuentasDeFinanzas() : CuentasDelModulo(
    "fin",
    Rutas: 8,
    Permisos: 4,
    Migraciones: [
        "0001_credito_documentos_abonos_saldos_favor:8dabaca04709",
        "0002_candado_de_cliente:69f268c01a64",
        "0003_indice_de_cartera_para_reportes:aa74ca90fe71",
    ]);
