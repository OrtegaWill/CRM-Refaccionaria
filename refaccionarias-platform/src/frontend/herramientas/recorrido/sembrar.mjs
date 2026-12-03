// Siembra del recorrido (IT-049, punto 6): todo por la API del servidor, con datos INVENTADOS. Las contraseñas se generan al azar
// y no se imprimen. Devuelve lo que el guion necesita: usuarios, ids y los importes de partida.
import { randomBytes } from 'node:crypto';
import { permisosDeRodeo, rodeoDeLaSerie } from './rodeos.mjs';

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
];
export const PERMISOS_SUPERVISOR = [
  ...PERMISOS_CAJERO,
  'pos.corte.autorizar_diferencia',
  'pos.turno.reabrir',
  // El supervisor ve la línea de crédito del cliente al vender y puede autorizar un excedente.
  'fin.credito.administrar',
  'fin.credito.autorizar_excedente',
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

export async function usuarioConRol(c, admin, empresaId, acceso, nombre, permisos) {
  const alta = await c.exigir([201], 'POST', '/core/usuarios', {
    token: admin,
    cuerpo: { nombreAcceso: acceso, nombre },
  });
  const rol = await c.exigir([201], 'POST', '/core/roles', {
    token: admin,
    cuerpo: {
      nombre: 'Rol ' + acceso,
      permisos: permisos.map((x) => (typeof x === 'string' ? { permiso: x, limite: null } : x)),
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

/** `conRodeos`: aplica los rodeos de `rodeos.mjs` (errores del servidor que corrige IT-051). */
export async function sembrar(c, { contrasenaTemporal, conRodeos = true }) {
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
  const cajero = await usuarioConRol(c, admin, empresaId, 'cajero1', 'Cajero de prueba', [
    ...PERMISOS_CAJERO,
    ...permisosDeRodeo(conRodeos),
  ]);
  const cajero2 = await usuarioConRol(c, admin, empresaId, 'cajero2', 'Segundo cajero de prueba', [
    ...PERMISOS_CAJERO,
    ...permisosDeRodeo(conRodeos),
  ]);
  const supervisor = await usuarioConRol(
    c,
    admin,
    empresaId,
    'supervisor1',
    'Supervisor de prueba',
    [...PERMISOS_SUPERVISOR, ...permisosDeRodeo(conRodeos)],
  );

  // 3. Caja y motivos.
  const caja = await c.exigir([201], 'POST', '/pos/cajas', {
    token: admin,
    cuerpo: { clave: 'C1', nombre: 'Caja uno' },
  });
  const caja2 = await c.exigir([201], 'POST', '/pos/cajas', {
    token: admin,
    cuerpo: { clave: 'C2', nombre: 'Caja dos' },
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
  if (conRodeos) await rodeoDeLaSerie(c, admin); // RODEO (rodeos.mjs): IT-051 lo corrige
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
    cajero2,
    supervisor,
    cajaId: caja.id,
    caja2Id: caja2.id,
    motivoCaja: motivoCaja.id,
    producto,
    cliente,
    almacenId: almacen.id,
    listaId: lista.id,
  };
}
