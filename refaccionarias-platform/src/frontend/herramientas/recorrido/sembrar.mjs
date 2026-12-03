// Siembra del recorrido (IT-049, punto 6): todo por la API del servidor, con datos INVENTADOS. Las contraseñas se generan al azar
// y no se imprimen. Devuelve lo que el guion necesita: usuarios, ids y los importes de partida.
import { randomBytes } from 'node:crypto';

/** Contraseña al azar de 8 caracteres (la política del servidor admite de 4 a 8). Nunca se imprime. */
const clave = () => randomBytes(6).toString('base64url').slice(0, 8);

export const PERMISOS_CAJERO = [
  'ven.venta.crear',
  'pos.turno.abrir',
  'pos.movimiento.registrar',
  'pos.corte.realizar',
  'pos.cobro.registrar',
  'fin.abono.registrar',
  'cat.producto.consultar',
  'cat.precio.consultar',
  'inv.existencia.consultar',
  'ter.tercero.consultar',
  // HALLAZGO DEL SERVIDOR: GET /core/catalogos/{nombre} (formas de pago y motivos) exige `core.parametro.editar` (catalogo-api.md, línea 103).
  // Sin él el cajero no ve las formas de pago y no puede cobrar. Se le da aquí para seguir el recorrido; se reporta al coordinador.
  'core.parametro.editar',
];
export const PERMISOS_SUPERVISOR = [
  ...PERMISOS_CAJERO,
  'pos.corte.autorizar_diferencia',
  'pos.turno.reabrir',
];

// Datos de partida (inventados). Los importes del guion se calculan a partir de estos números.
export const DATOS = {
  precioConIva: 116.0, // el precio de lista incluye 16 % de IVA
  existencia: 50,
  costo: 40,
  fondo: 500,
  limiteCredito: 5000,
  diasPlazo: 30,
};

async function usuarioConRol(c, admin, empresaId, acceso, nombre, permisos) {
  const alta = await c.exigir([201], 'POST', '/core/usuarios', {
    token: admin,
    cuerpo: { nombreAcceso: acceso, nombre },
  });
  const rol = await c.exigir([201], 'POST', '/core/roles', {
    token: admin,
    cuerpo: {
      nombre: 'Rol ' + acceso,
      permisos: permisos.map((permiso) => ({ permiso, limite: null })),
    },
  });
  await c.exigir([201], 'POST', `/core/usuarios/${alta.id}/asignaciones`, {
    token: admin,
    cuerpo: { rolId: rol.id, tipoAlcance: 'empresa', alcanceId: empresaId },
  });
  const nueva = clave();
  const s = await c.iniciarSesion(acceso, alta.contrasenaTemporal);
  await c.exigir([204], 'POST', '/core/sesiones/contrasena', {
    token: s.token,
    cuerpo: { contrasenaActual: alta.contrasenaTemporal, contrasenaNueva: nueva },
  });
  return { acceso, contrasena: nueva, id: alta.id };
}

export async function sembrar(c, { contrasenaTemporal }) {
  // 1. El administrador cambia su contraseña temporal.
  const claveAdmin = clave();
  const primera = await c.iniciarSesion('admin', contrasenaTemporal);
  await c.exigir([204], 'POST', '/core/sesiones/contrasena', {
    token: primera.token,
    cuerpo: { contrasenaActual: contrasenaTemporal, contrasenaNueva: claveAdmin },
  });
  const admin = (await c.iniciarSesion('admin', claveAdmin)).token;
  const empresas = await c.exigir([200], 'GET', '/core/empresas', { token: admin });
  const empresaId = (empresas.datos ?? empresas)[0].id;

  // 2. Cajero y supervisor, cada uno con su rol.
  const cajero = await usuarioConRol(
    c,
    admin,
    empresaId,
    'cajero1',
    'Cajero de prueba',
    PERMISOS_CAJERO,
  );
  const supervisor = await usuarioConRol(
    c,
    admin,
    empresaId,
    'supervisor1',
    'Supervisor de prueba',
    PERMISOS_SUPERVISOR,
  );

  // 3. Caja y motivos.
  const caja = await c.exigir([201], 'POST', '/pos/cajas', {
    token: admin,
    cuerpo: { clave: 'C1', nombre: 'Caja uno' },
  });
  const motivoCaja = await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: admin,
    cuerpo: { clave: 'RET', descripcion: 'Retiro a bóveda', tipo: 'movimientoCaja' },
  });
  const motivoInv = await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: admin,
    cuerpo: { clave: 'ENT', descripcion: 'Existencia inicial', tipo: 'inventario' },
  });

  // 4. Tienda: unidad, impuesto, lista, almacén y parámetros.
  const unidad = await c.exigir([201], 'POST', '/cat/unidades', {
    token: admin,
    cuerpo: { clave: 'PZA', nombre: 'Pieza' },
  });
  const iva = await c.exigir([201], 'POST', '/cat/impuestos', {
    token: admin,
    cuerpo: { clave: 'IVA16', nombre: 'IVA 16 %', tasa: 16 },
  });
  const lista = await c.exigir([201], 'POST', '/cat/listas-precio', {
    token: admin,
    cuerpo: { clave: 'MOSTRADOR', nombre: 'Lista de mostrador', impuestoIncluido: true },
  });
  // HALLAZGO DEL SERVIDOR: la sucursal nace con la serie `ven.documento` (SeriesDeFolio.cs:22), pero VEN pide folio de `ven.venta`
  // (ConfirmarVenta.cs:28) y responde 422 core.serie.no_disponible. Se crea aquí esa serie, con otro prefijo, para seguir el recorrido.
  await c.exigir([201], 'POST', '/core/series', {
    token: admin,
    cuerpo: { tipoDocumento: 'ven.venta', prefijo: 'S1W-', siguiente: 1, longitud: 6 },
  });
  const almacen = await c.exigir([201], 'POST', '/inv/almacenes', {
    token: admin,
    cuerpo: { clave: 'PRINCIPAL', nombre: 'Almacén principal', tipo: 'vendible' },
  });
  await c.exigir([200], 'PUT', '/core/parametros/ven.almacen_venta', {
    token: admin,
    cuerpo: { nivel: 'sucursal', valor: almacen.id },
  });
  await c.exigir([200], 'PUT', '/core/parametros/ven.lista_precio_por_omision', {
    token: admin,
    cuerpo: { nivel: 'empresa', valor: lista.id },
  });

  // 5. Producto con precio con impuesto y existencia.
  const producto = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: admin,
    cuerpo: {
      tipo: 'producto',
      codigo: 'BAL-001',
      nombre: 'Balata delantera de prueba',
      unidadMedidaId: unidad.id,
      impuestoIds: [iva.id],
    },
  });
  await c.exigir([201], 'POST', '/cat/precios', {
    token: admin,
    cuerpo: { conceptoId: producto.id, listaPrecioId: lista.id, importe: DATOS.precioConIva },
  });
  await c.exigir([201], 'POST', '/inv/movimientos', {
    token: admin,
    cuerpo: {
      tipo: 'entrada_ajuste',
      conceptoId: producto.id,
      almacenId: almacen.id,
      cantidad: DATOS.existencia,
      costoUnitario: DATOS.costo,
      motivoId: motivoInv.id,
      observaciones: 'Existencia inicial del recorrido',
    },
  });

  // 6. Cliente con línea de crédito.
  const cliente = await c.exigir([201], 'POST', '/ter/terceros', {
    token: admin,
    cuerpo: {
      tipoPersona: 'moral',
      nombre: 'Transportes Ficticios SA',
      roles: ['cliente'],
      confirmaDistinto: true,
    },
  });
  await c.exigir([200, 201], 'PUT', `/fin/creditos/${cliente.id}`, {
    token: admin,
    cuerpo: { limite: DATOS.limiteCredito, diasPlazo: DATOS.diasPlazo },
  });

  return {
    admin,
    claveAdmin,
    empresaId,
    cajero,
    supervisor,
    cajaId: caja.id,
    motivoCaja: motivoCaja.id,
    producto,
    cliente,
    almacenId: almacen.id,
    listaId: lista.id,
  };
}
