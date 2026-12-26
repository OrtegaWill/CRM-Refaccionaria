using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Inventarios (inv): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeInventarios() : CuentasDelModulo(
    "inv",
    Rutas: 54,
    Permisos: 12,
    Migraciones: [
        "0001_almacenes_movimientos_saldos_reservas:c2235acd4597",
        "0002_conteos_ajustes_traspasos:753ff5bbda3e",
        "0003_indice_de_rotacion_para_reportes:6e33acf52b40",
        "0004_indice_de_entrada_para_reportes:ac958d74f76a",
        "0005_reserva_en_el_movimiento:66f8dcb9849e",
        "0006_traspasos_entre_sucursales:8da23c67336f",
        "0007_lineas_esperadas_de_documentos_en_lotes:1b3b9741b0dc",
    ]);
