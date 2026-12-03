// RODEOS DE ERRORES DEL SERVIDOR (IT-049, hallazgos del recorrido). Todo lo que sigue existe solo porque el servidor tiene dos
// errores que corrige IT-051; cuando esa iteración esté integrada, este archivo se borra y se corre con `--sin-rodeos` (que
// ya lo ignora). Están juntos y marcados para poder quitarlos de una vez.
//
//   1. Serie de folios: la sucursal nace con la serie `ven.documento` (src/backend/Modulos/Core/Core.Dominio/SeriesDeFolio.cs:22), pero VEN pide folio de
//      `ven.venta` (src/backend/Modulos/Ventas/Ventas.Aplicacion/ConfirmarVenta.cs:28) y responde 422 `core.serie.no_disponible`. Se crea aquí esa serie.
//   2. Permiso del cajero: `GET /core/catalogos/{nombre}` (formas de pago y motivos) exige `core.parametro.editar`
//      (src/backend/Modulos/Core/Core.Api/RutasTransversales.cs:39; catalogo-api.md, línea 103), un permiso de administrador. Sin él el cajero no ve las formas de pago y no puede cobrar.
//      Se le da aquí a los roles de cajero y supervisor.

export const PERMISO_RODEO_DEL_CATALOGO = 'core.parametro.editar';

/** Rodeo 1: crea la serie que VEN pide. */
export async function rodeoDeLaSerie(c, admin) {
  await c.exigir([201], 'POST', '/core/series', {
    token: admin,
    cuerpo: { tipoDocumento: 'ven.venta', prefijo: 'S1W-', siguiente: 1, longitud: 6 },
  });
}

/** Rodeo 2: los permisos extra de los roles de cajero y supervisor. */
export const permisosDeRodeo = (conRodeos) => (conRodeos ? [PERMISO_RODEO_DEL_CATALOGO] : []);
