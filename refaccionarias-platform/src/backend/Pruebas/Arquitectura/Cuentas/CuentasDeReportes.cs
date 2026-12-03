using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Reportes (rep): lo que declara el módulo para las pruebas que cuentan (IT-056). Solo lectura: ninguna escritura.</summary>
public sealed record CuentasDeReportes() : CuentasDelModulo(
    "rep",
    Rutas: 3,
    Permisos: 6,
    Migraciones: [
        "0001_parametros_de_reportes:9b4da0e3bbd2",
    ]);
