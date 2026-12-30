// Siembra del recorrido «manual» (IT-1150, parte B): datos VEROSÍMILES e inventados para las capturas del manual de usuario, todo
// por la API. Parte de las listas de `src/backend/herramientas-demo/GeneradorDemo/Datos/*.json` (DEC-270, IT-588: marcas, piezas,
// nombres de persona y de empresa inventados), que se LEEN y no se tocan. De esas listas no toma: las claves internas `demo.*`,
// los correos (dominio reservado de pruebas), el nombre de la organización del generador ni los RFC del SAT para pruebas.
//
// Reglas (ficha IT-1150 y cola del manual, decisiones 1 a 3; GUIA-DE-ESTILO.md, regla 1):
//   - empresa y sucursal con nombre neutro inventado («Refaccionaria Sucursal Centro»); la instalación del recorrido nace con
//     textos «de prueba» (`entorno-real.mjs`), así que la empresa, la sucursal y el administrador se renombran aquí;
//   - claves de usuario sin prefijo (`cajero1`, `supervisor1`…) y nombres de persona comunes inventados;
//   - productos con marca inventada y código ordinario (`RDX-1001`); clientes con RFC de dígito verificador incorrecto y
//     teléfonos cuyo número local empieza en 0 (no existen en México); ningún correo;
//   - ningún texto con las palabras prohibidas de `comprobar-manual.mjs` (la siembra se niega a empezar si alguno las trae).
// No timbra (nota interna de la ficha): Facturación enciende `fis` solo en su propia copia.
//
// La API no admite fechas pasadas: todo lo sembrado queda con la fecha del día de la corrida. El historial queda «del día»
// (varias ventas, cobros, un abono, cortes cuadrado y con diferencia, cotizaciones, documentos pendientes y a crédito).
// Las contraseñas se generan al azar (`sembrar.mjs`) y no se imprimen.
import { randomBytes, randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { rutaDe } from '../rutas.mjs';
import { sql as sqlDelEntorno } from './entorno-real.mjs';
import { copiaDeRol } from './sembrar.mjs';

/** Carpeta de las listas del generador (solo lectura). */
export const DATOS_GENERADOR = rutaDe(
  '../../../backend/herramientas-demo/GeneradorDemo/Datos',
  import.meta.url,
);

/** Nombres visibles del negocio (decisión 1 de la cola; los revisa Ortega en el PR). */
export const NEGOCIO = Object.freeze({
  empresa: 'Refaccionaria Centro',
  sucursal: 'Refaccionaria Sucursal Centro',
});

/** Un correo con dominio de pruebas (o cualquier correo): la siembra no muestra ninguno (decisión 2 de la cola). */
export const PARECE_CORREO = /[^\s@]+@[^\s@]+\.[^\s@]+/;

/** Lee las tres listas del generador que usa la siembra. */
export function leerDatosDelGenerador(dir = DATOS_GENERADOR) {
  const leer = (n) => JSON.parse(readFileSync(join(dir, `${n}.json`), 'utf8'));
  return { catalogo: leer('catalogo'), terceros: leer('terceros'), textos: leer('textos') };
}

// ——— RFC con dígito verificador incorrecto ———

const TABLA_RFC = '0123456789ABCDEFGHIJKLMN&OPQRSTUVWXYZ Ñ';

/** Dígito verificador del SAT para los primeros 11 (moral) o 12 (física) caracteres de un RFC. */
export function digitoVerificadorRfc(sinDigito) {
  const base = sinDigito.length === 11 ? ' ' + sinDigito : sinDigito;
  if (base.length !== 12) throw new Error(`RFC sin dígito de largo inválido: ${sinDigito}`);
  let suma = 0;
  for (let i = 0; i < 12; i++) {
    const v = TABLA_RFC.indexOf(base[i]);
    if (v < 0) throw new Error(`Carácter inválido en RFC: ${base[i]}`);
    suma += v * (13 - i);
  }
  const r = suma % 11;
  return r === 0 ? '0' : 11 - r === 10 ? 'A' : String(11 - r);
}

/** El RFC con el dígito verificador cambiado por otro: tiene la forma de uno real y ninguno real puede coincidir. */
export function rfcConDigitoIncorrecto(sinDigito) {
  const bueno = digitoVerificadorRfc(sinDigito);
  const malo = bueno === '9' ? '1' : bueno === 'A' ? '3' : String((Number(bueno) + 3) % 10);
  return sinDigito + (malo === bueno ? '2' : malo);
}

const sinAcentos = (t) =>
  t
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .toUpperCase()
    .replace(/[^A-Z ]/g, '');
const IGNORADAS = new Set([
  'DE',
  'DEL',
  'LA',
  'LAS',
  'LOS',
  'EL',
  'Y',
  'SA',
  'CV',
  'S',
  'A',
  'C',
  'V',
]);

/** Letras del RFC: tres de la razón social (moral) o cuatro del nombre (física), con relleno «X». */
function letrasRfc(nombre, cuantas) {
  const palabras = sinAcentos(nombre)
    .split(/\s+/)
    .filter((p) => p && !IGNORADAS.has(p));
  let letras = palabras.map((p) => p[0]).join('');
  if (letras.length < cuantas) letras += (palabras[0] ?? 'X').slice(1);
  return (letras + 'XXXX').slice(0, cuantas);
}

// ——— Plan (puro: lo prueba `sembrar-manual.prueba.mjs`) ———

const LADAS = ['442', '477', '444', '449', '844', '81', '55'];
/** Teléfono de diez cifras cuyo número local empieza en 0: no se asigna en México. */
export function telefonoInventado(i) {
  const lada = LADAS[i % LADAS.length];
  const largo = 10 - lada.length;
  const cifras = String(((i + 1) * 7919) % 10 ** (largo - 1)).padStart(largo - 1, '0');
  const local = '0' + cifras;
  return `${lada} ${local.slice(0, largo - 4)} ${local.slice(largo - 4)}`;
}

/** Precio de lista con IVA incluido: el costo más 45 %, redondeado a 5 pesos. */
const precioDe = (costo) => Math.max(5, Math.round((costo * 1.45) / 5) * 5);

/** Usuarios de las capturas: clave sin prefijo, nombre común inventado del generador y rol de origen del servidor. */
const USUARIOS = [
  { acceso: 'cajero1', de: 'demo.cajero1', origen: 'Cajero' },
  { acceso: 'cajero2', de: 'demo.cajero2', origen: 'Cajero' },
  { acceso: 'supervisor1', de: 'demo.gerente', origen: 'Administrador de empresa' },
  { acceso: 'vendedor1', de: 'demo.vendedor', origen: 'Vendedor' },
  { acceso: 'almacenista1', de: 'demo.almacenista', origen: 'Almacenista' },
  { acceso: 'comprador1', de: 'demo.comprador', origen: 'Comprador' },
];

/**
 * Todo lo que se siembra, sin llamar a la API. Determinista: dos corridas dan los mismos nombres (AC-1297-4).
 * Lanza un error si algún texto trae una palabra prohibida o algo con forma de correo.
 */
export function planDeSiembra(datos = leerDatosDelGenerador()) {
  const { catalogo, terceros, textos } = datos;
  const persona = (clave) => {
    const p = textos.personal?.[clave];
    if (!p?.nombre) throw new Error(`El generador no trae a ${clave}`);
    return p.nombre;
  };

  const unidades = catalogo.unidades
    .filter((u) => u.clave !== 'SERV')
    .map(({ clave, nombre }) => ({ clave, nombre }));
  const productos = [];
  catalogo.familias.forEach((familia, f) => {
    familia.plantillas.slice(0, 2).forEach((pl, k) => {
      const i = productos.length;
      const marca = catalogo.marcas[i % catalogo.marcas.length];
      const costo = Math.round((pl.costo[0] + pl.costo[1]) / 2);
      productos.push({
        codigo: `${marca.prefijo}-${1001 + i * 7}`,
        nombre: `${pl.base} ${pl.variantes[(f + k) % pl.variantes.length]} ${marca.nombre}`,
        familia: familia.nombre,
        unidad: pl.unidad,
        costo,
        precio: precioDe(costo),
        // Existencias variadas; cada tercer producto también en la bodega; el 4.º con poca (para «sin existencia suficiente»).
        principal: i === 3 ? 2 : 8 + ((i * 11) % 37),
        bodega: i % 3 === 0 ? 6 + (i % 5) : 0,
      });
    });
  });
  // Umbrales: dos por debajo del punto de reorden (resurtido y «Por agotarse») y uno holgado.
  const umbrales = [
    { codigo: productos[1].codigo, minimo: 10, puntoReorden: 60, maximo: 80 },
    { codigo: productos[5].codigo, minimo: 8, puntoReorden: 50, maximo: 70 },
    { codigo: productos[9].codigo, minimo: 2, puntoReorden: 4, maximo: 60 },
  ];

  const clientes = [];
  terceros.clientesMorales.slice(0, 10).forEach((nombre, i) => {
    const fecha = `${String(90 + (i % 9)).padStart(2, '0')}${String(1 + (i % 12)).padStart(2, '0')}${String(10 + i).padStart(2, '0')}`;
    clientes.push({
      tipoPersona: 'moral',
      nombre,
      rfc: rfcConDigitoIncorrecto(`${letrasRfc(nombre, 3)}${fecha}${'AB'[i % 2]}${i % 10}`),
      telefono: telefonoInventado(i),
      credito: i < 4 ? { limite: 15000 + i * 5000, diasPlazo: 30 } : null,
    });
  });
  for (let i = 0; i < 5; i++) {
    const nombre = `${terceros.nombresDePila[(i * 7) % terceros.nombresDePila.length]} ${
      terceros.apellidos[(i * 3) % terceros.apellidos.length]
    } ${terceros.apellidos[(i * 3 + 11) % terceros.apellidos.length]}`;
    const fecha = `${70 + i * 4}${String(2 + i).padStart(2, '0')}${String(11 + i * 3).padStart(2, '0')}`;
    clientes.push({
      tipoPersona: 'fisica',
      nombre,
      rfc: rfcConDigitoIncorrecto(`${letrasRfc(nombre, 4)}${fecha}${'CD'[i % 2]}${i}`),
      telefono: telefonoInventado(20 + i),
      credito: null,
    });
  }
  const proveedores = terceros.proveedores.slice(0, 4).map((p, i) => ({
    tipoPersona: 'moral',
    nombre: p.nombre,
    rfc: rfcConDigitoIncorrecto(`${letrasRfc(p.nombre, 3)}0${5 + i}0${1 + i}1${5 + i}E${i}`),
    telefono: telefonoInventado(40 + i),
  }));

  const m = textos.motivos ?? {};
  const motivos = [
    { clave: 'RET', descripcion: m.retiro?.[0], tipo: 'movimientoCaja' },
    { clave: 'GAS', descripcion: m.retiro?.[1], tipo: 'movimientoCaja' },
    { clave: 'ENT', descripcion: 'Existencia inicial', tipo: 'inventario' },
    { clave: 'AJU', descripcion: m.ajuste?.[0], tipo: 'inventario' },
    { clave: 'MER', descripcion: m.merma?.[0], tipo: 'inventario' },
    { clave: 'CAN', descripcion: m.cancelacion?.[0], tipo: 'cancelacionVenta' },
    { clave: 'DEV', descripcion: m.devolucion?.[0], tipo: 'devolucionVenta' },
    { clave: 'DAN', descripcion: 'El cliente ya no necesita la pieza', tipo: 'devolucionAnticipo' },
    { clave: 'PER', descripcion: m.perdidaCotizacion?.[0], tipo: 'perdidaCotizacion' },
  ].filter((x) => x.descripcion);

  const plan = {
    negocio: { ...NEGOCIO },
    admin: { nombre: persona('demo.admin') },
    usuarios: USUARIOS.map((u) => ({ acceso: u.acceso, nombre: persona(u.de), origen: u.origen })),
    roles: [...new Set(USUARIOS.map((u) => u.origen))].map((origen) => ({
      origen,
      nombre: `${origen} de Sucursal Centro`,
    })),
    cajas: [
      { clave: 'C1', nombre: 'Caja uno' },
      { clave: 'C2', nombre: 'Caja dos' },
    ],
    almacenes: [
      { clave: 'PRINCIPAL', nombre: 'Almacén principal', tipo: 'vendible' },
      { clave: 'BODEGA', nombre: textos.almacenes?.bodega ?? 'Bodega trasera', tipo: 'vendible' },
    ],
    unidades,
    impuesto: { clave: 'IVA16', nombre: 'IVA 16 %', tasa: 16 },
    listas: [
      {
        clave: 'MOSTRADOR',
        nombre: catalogo.listas[0]?.nombre ?? 'Precio de mostrador',
        factor: 1,
      },
      { clave: 'MAYOREO', nombre: catalogo.listas[1]?.nombre ?? 'Precio de mayoreo', factor: 0.9 },
    ],
    motivos,
    productos,
    umbrales,
    clientes,
    proveedores,
    fondo: 1000,
    observaciones: {
      existencia: 'Existencia inicial de la sucursal',
      autorizacion: 'Revisado por la gerencia',
      cotizacion: textos.textos?.cotizacion ?? 'Precios sujetos a existencia',
    },
  };
  const malos = textosDelPlan(plan).filter(
    (t) => buscarPalabrasProhibidas(t).length || PARECE_CORREO.test(t),
  );
  if (malos.length)
    throw new Error('La siembra del manual trae textos prohibidos: ' + malos.join(' | '));
  return plan;
}

/** Todos los textos de un plan (claves, nombres, descripciones…), para revisarlos con la lista de palabras prohibidas. */
export function textosDelPlan(x, salida = []) {
  if (typeof x === 'string') salida.push(x);
  else if (Array.isArray(x)) for (const v of x) textosDelPlan(v, salida);
  else if (x && typeof x === 'object')
    for (const [k, v] of Object.entries(x)) {
      salida.push(k);
      textosDelPlan(v, salida);
    }
  return salida;
}

// ——— Ejecución por la API ———

/** Contraseña al azar de 8 caracteres (la política del servidor admite de 4 a 8). Nunca se imprime. */
const clave = () => randomBytes(6).toString('base64url').slice(0, 8);

/** Alta de un usuario con un rol ya existente y su contraseña propia (como `usuarioConClave` de `sembrar.mjs`). */
async function usuario(c, admin, empresaId, { acceso, nombre }, rolId) {
  const alta = await c.exigir([201], 'POST', '/core/usuarios', {
    token: admin,
    cuerpo: { nombreAcceso: acceso, nombre },
  });
  await c.exigir([201], 'POST', `/core/usuarios/${alta.id}/asignaciones`, {
    token: admin,
    cuerpo: { rolId, tipoAlcance: 'empresa', alcanceId: empresaId },
  });
  const nueva = clave();
  const s = await c.iniciarSesion(acceso, alta.contrasenaTemporal);
  await c.exigir([204], 'POST', '/core/sesiones/contrasena', {
    token: s.token,
    cuerpo: { contrasenaActual: alta.contrasenaTemporal, contrasenaNueva: nueva },
  });
  return { acceso, nombre, contrasena: nueva, id: alta.id };
}

/** Una operación que puede pedir autorización (428): la aprueba el administrador y se repite (como `detalles-rediseno.mjs`). */
async function conAutorizacion(c, admin, ruta, token, cuerpo, esperados, motivo) {
  const id = randomUUID();
  let r = await c.llamar('POST', ruta, { token, cuerpo, clave: id });
  if (r.estado === 428) {
    const solicitud = r.cuerpo?.solicitudId;
    await c.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${solicitud}/aprobar`, {
      token: admin,
      cuerpo: { motivo },
    });
    r = await c.llamar('POST', ruta, {
      token,
      cuerpo: { ...cuerpo, autorizacionId: solicitud },
      clave: id,
    });
  }
  if (!esperados.includes(r.estado))
    throw new Error(`POST ${ruta} -> ${r.estado}: ${r.texto.slice(0, 400)}`);
  return r.cuerpo;
}

/**
 * Los catálogos que siembra la migración `core/0005` llevan «(valor de prueba)» en el nombre (formas de pago y monedas). La
 * devolución, el reembolso, la cancelación y la caja muestran la forma de pago, así que las capturas lo verían: se renombran
 * aquí, en el entorno desechable, con el nombre llano (DEC-345; corrida 52699815324 de IT-1298, capturas 02 a 04 de
 * devoluciones). La migración no se toca: es un hallazgo de producto para una ficha de datos iniciales.
 */
export const SQL_CATALOGOS_SIN_MARCA = Object.freeze([
  "UPDATE core_forma_pago SET descripcion = TRIM(REPLACE(descripcion, '(valor de prueba)', '')) " +
    "WHERE descripcion LIKE '%(valor de prueba)%'",
  "UPDATE core_moneda SET descripcion = TRIM(REPLACE(descripcion, '(valor de prueba)', '')) " +
    "WHERE descripcion LIKE '%(valor de prueba)%'",
]);

/**
 * Siembra el plan. Devuelve lo que necesitan el orquestador (`admin`, `claveAdmin`, `cajero`, `supervisor`) y los capítulos
 * (usuarios por clave, ids de cajas, almacenes, productos, clientes, proveedores y motivos). Lo básico (negocio, personas,
 * catálogo, existencias, terceros) es obligatorio; el historial del día se intenta paso por paso y lo que falle queda en
 * `avisos` (el recorrido lo cuenta como falla sin perder las capturas).
 */
export async function sembrarManual(
  c,
  { contrasenaTemporal, plan = planDeSiembra(), sql = sqlDelEntorno },
) {
  // 1. El administrador cambia su contraseña temporal.
  const claveAdmin = clave();
  const primera = await c.iniciarSesion('admin', contrasenaTemporal);
  await c.exigir([204], 'POST', '/core/sesiones/contrasena', {
    token: primera.token,
    cuerpo: { contrasenaActual: contrasenaTemporal, contrasenaNueva: claveAdmin },
  });
  const sesionAdmin = await c.iniciarSesion('admin', claveAdmin);
  const admin = sesionAdmin.token;
  const t = admin;

  // 2. Empresa, sucursal y administrador con nombre neutro (la instalación del recorrido los crea «de prueba»).
  const empresa = (await c.exigir([200], 'GET', '/core/empresas', { token: t })).datos[0];
  const empresaId = empresa.id;
  await c.exigir([200], 'PUT', `/core/empresas/${empresaId}`, {
    token: t,
    cuerpo: {
      razonSocial: plan.negocio.empresa,
      identificadorFiscal: empresa.identificadorFiscal,
      moneda: empresa.moneda,
      zonaHoraria: empresa.zonaHoraria,
      preciosConImpuesto: empresa.preciosConImpuesto,
      version: empresa.version,
    },
  });
  const sucursal = (
    await c.exigir([200], 'GET', '/core/sucursales?pagina=1&tamano=20', { token: t })
  ).datos[0];
  await c.exigir([200], 'PUT', `/core/sucursales/${sucursal.id}`, {
    token: t,
    cuerpo: {
      nombre: plan.negocio.sucursal,
      zonaHoraria: sucursal.zonaHoraria ?? null,
      version: sucursal.version,
    },
  });
  const yo = await c.exigir([200], 'GET', `/core/usuarios/${sesionAdmin.usuarioId}`, { token: t });
  await c.exigir([200], 'PUT', `/core/usuarios/${yo.id}`, {
    token: t,
    cuerpo: { nombre: plan.admin.nombre, version: yo.version },
  });

  // Formas de pago y monedas de la migración sin «(valor de prueba)».
  for (const q of SQL_CATALOGOS_SIN_MARCA) sql(q);

  // 3. Personas: una copia por rol de origen (DEC-080), con nombre propio, y cada usuario con la suya.
  const roles = {};
  for (const r of plan.roles)
    roles[r.origen] = (await copiaDeRol(c, { admin }, r.origen, r.nombre)).id;
  const usuarios = {};
  for (const u of plan.usuarios)
    usuarios[u.acceso] = await usuario(c, admin, empresaId, u, roles[u.origen]);

  // 4. Cajas, motivos, unidades, impuesto, listas, almacenes y parámetros de venta.
  const cajas = {};
  for (const x of plan.cajas)
    cajas[x.clave] = (await c.exigir([201], 'POST', '/pos/cajas', { token: t, cuerpo: x })).id;
  const motivos = {};
  for (const x of plan.motivos)
    motivos[x.clave] = (
      await c.exigir([201], 'POST', '/core/catalogos/motivos', { token: t, cuerpo: x })
    ).id;
  const unidades = {};
  for (const x of plan.unidades)
    unidades[x.clave] = (
      await c.exigir([201], 'POST', '/cat/unidades', { token: t, cuerpo: x })
    ).id;
  const iva = await c.exigir([201], 'POST', '/cat/impuestos', { token: t, cuerpo: plan.impuesto });
  const listas = {};
  for (const { factor: _f, ...x } of plan.listas)
    listas[x.clave] = (
      await c.exigir([201], 'POST', '/cat/listas-precio', {
        token: t,
        cuerpo: { ...x, impuestoIncluido: true },
      })
    ).id;
  const almacenes = {};
  for (const x of plan.almacenes)
    almacenes[x.clave] = (
      await c.exigir([201], 'POST', '/inv/almacenes', { token: t, cuerpo: x })
    ).id;
  await c.exigir([200], 'PUT', '/core/parametros/ven.almacen_venta', {
    token: t,
    cuerpo: { nivel: 'sucursal', valor: almacenes.PRINCIPAL },
  });
  await c.exigir([200], 'PUT', '/core/parametros/ven.lista_precio_por_omision', {
    token: t,
    cuerpo: { nivel: 'empresa', valor: listas.MOSTRADOR },
  });

  // 5. Productos con precio en cada lista y existencia inicial por almacén; umbrales.
  const productos = {};
  for (const p of plan.productos) {
    const alta = await c.exigir([201], 'POST', '/cat/conceptos', {
      token: t,
      cuerpo: {
        tipo: 'producto',
        codigo: p.codigo,
        nombre: p.nombre,
        unidadMedidaId: unidades[p.unidad],
        impuestoIds: [iva.id],
      },
    });
    productos[p.codigo] = { id: alta.id, codigo: p.codigo, nombre: p.nombre, precio: p.precio };
    for (const l of plan.listas)
      await c.exigir([201], 'POST', '/cat/precios', {
        token: t,
        cuerpo: {
          conceptoId: alta.id,
          listaPrecioId: listas[l.clave],
          importe: Math.round(p.precio * l.factor),
        },
      });
    for (const [almacen, cantidad] of [
      ['PRINCIPAL', p.principal],
      ['BODEGA', p.bodega],
    ])
      if (cantidad > 0)
        await c.exigir([201], 'POST', '/inv/movimientos', {
          token: t,
          cuerpo: {
            tipo: 'entrada_ajuste',
            conceptoId: alta.id,
            almacenId: almacenes[almacen],
            cantidad,
            costoUnitario: p.costo,
            motivoId: motivos.ENT,
            observaciones: plan.observaciones.existencia,
          },
        });
  }
  for (const { codigo, ...umbral } of plan.umbrales)
    await c.exigir([200, 201], 'PUT', '/inv/productos-almacen', {
      token: t,
      cuerpo: { conceptoId: productos[codigo].id, almacenId: almacenes.PRINCIPAL, ...umbral },
    });

  // 6. Clientes (algunos con crédito) y proveedores: RFC de dígito incorrecto, teléfono inventado, sin correo.
  const alta = (x, rol) =>
    c.exigir([201], 'POST', '/ter/terceros', {
      token: t,
      cuerpo: {
        tipoPersona: x.tipoPersona,
        nombre: x.nombre,
        identificadorFiscal: x.rfc,
        telefono: x.telefono,
        roles: [rol],
        confirmaDistinto: true,
      },
    });
  const clientes = [];
  for (const x of plan.clientes) {
    const cl = await alta(x, 'cliente');
    if (x.credito)
      await c.exigir([200, 201], 'PUT', `/fin/creditos/${cl.id}`, { token: t, cuerpo: x.credito });
    clientes.push({ id: cl.id, nombre: x.nombre, credito: Boolean(x.credito) });
  }
  const proveedores = [];
  for (const x of plan.proveedores)
    proveedores.push({ id: (await alta(x, 'proveedor')).id, nombre: x.nombre });

  const s = {
    admin,
    claveAdmin,
    empresaId,
    sucursalId: sucursal.id,
    negocio: plan.negocio,
    usuarios,
    // Los nombres que espera el orquestador (`siembra.json` lleva `cajero` y `supervisor`).
    cajero: usuarios.cajero1,
    cajero2: usuarios.cajero2,
    supervisor: usuarios.supervisor1,
    cajas,
    motivos,
    unidades,
    ivaId: iva.id,
    listas,
    listaId: listas.MOSTRADOR,
    almacenes,
    almacenId: almacenes.PRINCIPAL,
    productos,
    clientes,
    proveedores,
    avisos: [],
  };
  await historialDelDia(c, s, plan);
  return s;
}

/** Un paso del historial: si falla, se anota y se sigue (las listas quedan con menos filas, no vacías del todo). */
async function intentar(s, que, f) {
  try {
    return await f();
  } catch (e) {
    s.avisos.push(`${que}: ${String(e?.message ?? e).slice(0, 300)}`);
    return null;
  }
}

/**
 * Lo que vuelve útiles las listas: dos turnos de `cajero2` en «Caja dos» (uno cuadrado y otro con diferencia, ambos
 * cerrados), ventas de contado, un abono, documentos pendientes de cobro y a crédito, y cotizaciones. `cajero1` queda sin
 * turno abierto y «Caja uno» libre (la primera captura de Caja es la apertura, IT-1299).
 */
async function historialDelDia(c, s, plan) {
  const t = s.admin;
  const formas = await intentar(
    s,
    'formas de pago',
    async () =>
      (await c.exigir([200], 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', { token: t }))
        .datos,
  );
  const ef = formas?.find((f) => f.tipo === 'efectivo');
  if (!ef) {
    s.avisos.push('historial: no hay forma de pago en efectivo');
    return;
  }
  const lista = Object.values(s.productos);
  // Solo productos con existencia de sobra en el almacén de venta.
  const conExistencia = plan.productos
    .filter((p) => p.principal >= 10)
    .map((p) => s.productos[p.codigo]);
  const linea = (p, cantidad) => ({ lineaId: randomUUID(), conceptoId: p.id, cantidad });
  const cajero = (await c.iniciarSesion(s.cajero2.acceso, s.cajero2.contrasena)).token;
  const vendedor = (
    await c.iniciarSesion(s.usuarios.vendedor1.acceso, s.usuarios.vendedor1.contrasena)
  ).token;
  const credito = s.clientes.filter((x) => x.credito);

  const turno = async (ventas, faltante) => {
    const abierto = await c.exigir([201], 'POST', '/pos/turnos', {
      token: cajero,
      cuerpo: { cajaId: s.cajas.C2, fondoInicial: plan.fondo },
    });
    let cobrado = 0;
    for (const [i, cantidad] of ventas.entries()) {
      const p = conExistencia[i % conExistencia.length];
      const total = cantidad * p.precio;
      const ok = await intentar(s, `venta de contado ${p.codigo}`, () =>
        c.exigir([201], 'POST', '/pos/ventas', {
          token: cajero,
          cuerpo: {
            documentoId: randomUUID(),
            lineas: [linea(p, cantidad)],
            totalEsperado: total,
            aCredito: false,
            pagos: [{ pagoId: randomUUID(), formaPagoId: ef.clave, importe: total }],
          },
        }),
      );
      if (ok) cobrado += total;
    }
    if (credito[0]) {
      const ok = await intentar(s, 'abono de un cliente', () =>
        c.exigir([201], 'POST', '/pos/cobros', {
          token: cajero,
          cuerpo: {
            documentoTipo: 'fin.abono',
            documentoId: randomUUID(),
            pagos: [{ pagoId: randomUUID(), formaPagoId: ef.clave, importe: 500 }],
            abono: { terceroId: credito[0].id, excedente: 'saldoFavor' },
          },
        }),
      );
      if (ok) cobrado += 500;
    }
    const vigente = await c.exigir([200], 'GET', `/pos/turnos/${abierto.id}`, { token: cajero });
    await conAutorizacion(
      c,
      t,
      `/pos/turnos/${abierto.id}/corte`,
      cajero,
      {
        corteId: randomUUID(),
        version: vigente.version,
        declarado: [{ formaPagoId: ef.clave, importe: plan.fondo + cobrado - faltante }],
      },
      [200, 201],
      plan.observaciones.autorizacion,
    );
  };
  // Las ventas se registran antes que el crédito y las cotizaciones: así la venta a crédito no deja sin crédito al abono.
  await intentar(s, 'turno cuadrado', () => turno([2, 1, 3, 1, 2, 1], 0));
  await intentar(s, 'turno con diferencia', () => turno([1, 2, 1], 20));

  // Documentos pendientes de cobro (los cobra el capítulo de Caja) y a crédito.
  for (const [i, cliente] of s.clientes.slice(4, 7).entries()) {
    const p = conExistencia[(i + 2) % conExistencia.length];
    await intentar(s, `documento pendiente de ${cliente.nombre}`, () =>
      c.exigir([201], 'POST', '/ven/documentos', {
        token: vendedor,
        cuerpo: {
          documentoId: randomUUID(),
          clienteId: cliente.id,
          lineas: [linea(p, 1 + i)],
          totalEsperado: (1 + i) * p.precio,
          aCredito: false,
        },
      }),
    );
  }
  for (const [i, cliente] of credito.slice(1, 3).entries()) {
    const p = conExistencia[(i + 5) % conExistencia.length];
    await intentar(s, `venta a crédito de ${cliente.nombre}`, () =>
      conAutorizacion(
        c,
        t,
        '/ven/documentos',
        vendedor,
        {
          documentoId: randomUUID(),
          clienteId: cliente.id,
          lineas: [linea(p, 2)],
          totalEsperado: 2 * p.precio,
          aCredito: true,
        },
        [201],
        plan.observaciones.autorizacion,
      ),
    );
  }
  // La cotización exige su vigencia configurada (`ven.cotizacion_vigencia_dias`); la instalación del recorrido no la trae
  // (igual que `cotizaciones.mjs`, 15 días a nivel empresa).
  await intentar(s, 'vigencia de las cotizaciones', () =>
    c.exigir([200], 'PUT', '/core/parametros/ven.cotizacion_vigencia_dias', {
      token: t,
      cuerpo: { nivel: 'empresa', valor: '15' },
    }),
  );
  for (const [i, cliente] of s.clientes.slice(0, 3).entries()) {
    const ps = [lista[i], lista[i + 6]].filter(Boolean);
    await intentar(s, `cotización de ${cliente.nombre}`, () =>
      c.exigir([201], 'POST', '/ven/cotizaciones', {
        token: vendedor,
        cuerpo: {
          cotizacionId: randomUUID(),
          clienteId: cliente.id,
          lineas: ps.map((p) => linea(p, 1)),
          totalEsperado: ps.reduce((suma, p) => suma + p.precio, 0),
        },
      }),
    );
  }
}
