// Siembra VEROSÍMIL para las capturas del manual de usuario (IT-1150): todo por la API, con las listas inventadas del generador
// (`herramientas-demo/GeneradorDemo/Datos`, DEC-270). Ningún texto visible lleva las palabras prohibidas del manual, no hay
// correos y los RFC de terceros tienen el dígito verificador equivocado a propósito. Las contraseñas se generan y no se imprimen.
//
// Límite: el servidor fecha cada documento con su propio reloj, así que por la API todo queda con la fecha del día.
import { randomBytes, randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { rutaDe } from '../rutas.mjs';
import { copiaDeRol, usuarioConClave } from './sembrar.mjs';

const DATOS_DEL_GENERADOR = '../../../backend/herramientas-demo/GeneradorDemo/Datos/';
const leer = (n) =>
  JSON.parse(readFileSync(rutaDe(`${DATOS_DEL_GENERADOR}${n}.json`, import.meta.url), 'utf8'));

/** Nombres visibles del negocio (decisión 1 de la cola del manual: propuesta, pendiente de Ortega). */
export const NEGOCIO = {
  organizacion: 'Refaccionaria Centro',
  empresa: 'Refaccionaria Sucursal Centro S.A. de C.V.',
  sucursal: 'Sucursal Centro',
  administrador: 'Ramiro Elizondo Cantú',
};

const PIEZAS_POR_PRODUCTO = 40;
const IVA = 1.16;
const cts = (n) => Math.round(n * 100);
const clave = () => randomBytes(6).toString('base64url').slice(0, 8);

const VALORES_RFC = '0123456789ABCDEFGHIJKLMN&OPQRSTUVWXYZ Ñ';

/** El dígito verificador que tendría un RFC de persona moral, dadas sus primeras 11 posiciones. */
export function digitoVerificador(sinDigito) {
  const t = ` ${sinDigito}`;
  const suma = [...t].reduce((s, l, i) => s + VALORES_RFC.indexOf(l) * (13 - i), 0);
  const d = 11 - (suma % 11);
  return d === 11 ? '0' : d === 10 ? 'A' : String(d);
}

/** RFC con forma de RFC y dígito equivocado: no puede ser el de nadie. */
export function rfcConDigitoEquivocado(i) {
  const base = `${'BDFGKLMNPRST'[i % 12]}${'AEIOU'[i % 5]}R${String(10 + (i % 15)).padStart(2, '0')}0${1 + (i % 9)}1${i % 10}K${1 + (i % 8)}`;
  const bueno = digitoVerificador(base);
  return base + (bueno === '7' ? '3' : '7');
}

/** Teléfono inventado: el número local empieza en 0, que no existe. */
export const telefono = (i) => `771 0${String(10 + i).padStart(2, '0')} ${String(1000 + i * 37)}`;

/** Lo que se va a sembrar, armado con las listas del generador. */
export function datosDelManual() {
  const catalogo = leer('catalogo');
  const terceros = leer('terceros');
  const textos = leer('textos');
  const productos = [];
  for (const [i, familia] of catalogo.familias.entries())
    for (const [j, plantilla] of familia.plantillas.slice(0, 3).entries()) {
      const marca = catalogo.marcas[(i * 3 + j) % catalogo.marcas.length];
      const costo = Math.round((plantilla.costo[0] + plantilla.costo[1]) / 2);
      productos.push({
        codigo: `${marca.prefijo}-${1000 + productos.length * 7}`,
        nombre: `${plantilla.base} ${plantilla.variantes[0]} ${marca.nombre}`.slice(0, 120),
        unidad: plantilla.unidad,
        costo,
        precio: Math.round(costo * 1.45 * IVA),
      });
    }
  const personas = terceros.nombresDePila
    .slice(0, 8)
    .map((n, i) => `${n} ${terceros.apellidos[i]} ${terceros.apellidos[i + 8]}`);
  const personal = Object.values(textos.personal);
  const deRol = (rol, n = 0) => personal.filter((p) => p.rol === rol)[n];
  return {
    unidades: catalogo.unidades,
    impuesto: catalogo.impuesto,
    lista: catalogo.listas[0],
    productos,
    clientes: [
      ...terceros.clientesMorales.slice(0, 12).map((nombre) => ({ nombre, tipoPersona: 'moral' })),
      ...personas.map((nombre) => ({ nombre, tipoPersona: 'fisica' })),
    ],
    proveedores: terceros.proveedores.slice(0, 4).map((p) => p.nombre),
    personal: {
      cajero: deRol('Cajero'),
      cajero2: deRol('Cajero', 1),
      supervisor: deRol('Gerente de sucursal'),
      vendedor: deRol('Vendedor'),
      almacenista: deRol('Almacenista'),
      comprador: deRol('Comprador'),
    },
    cajas: [
      { clave: 'C1', nombre: textos.pcs.caja1 },
      { clave: 'C2', nombre: textos.pcs.caja2 },
    ],
    almacenes: textos.almacenes,
    motivos: [
      { clave: 'RET', tipo: 'movimientoCaja', descripcion: textos.motivos.retiro[0] },
      { clave: 'AJU', tipo: 'inventario', descripcion: textos.motivos.ajuste[0] },
      { clave: 'MER', tipo: 'inventario', descripcion: textos.motivos.merma[0] },
      { clave: 'CAN', tipo: 'cancelacionVenta', descripcion: textos.motivos.cancelacion[0] },
      { clave: 'DEV', tipo: 'devolucionVenta', descripcion: textos.motivos.devolucion[0] },
    ],
  };
}

/**
 * Siembra y devuelve lo que usan los capítulos: sesiones, usuarios e ids. `contrasenaTemporal` es la del administrador recién
 * creado. El nombre de la organización no se puede cambiar por la API: lo cambia `manual.mjs`.
 */
export async function sembrarManual(c, { contrasenaTemporal, datos = datosDelManual() }) {
  const claveAdmin = clave();
  const primera = await c.iniciarSesion('admin', contrasenaTemporal);
  await c.exigir([204], 'POST', '/core/sesiones/contrasena', {
    token: primera.token,
    cuerpo: { contrasenaActual: contrasenaTemporal, contrasenaNueva: claveAdmin },
  });
  const sesion = await c.iniciarSesion('admin', claveAdmin);
  const admin = sesion.token;
  const pedir = (metodo, ruta, cuerpo, token = admin, esperados = [200, 201, 204]) =>
    c.exigir(esperados, metodo, ruta, cuerpo === undefined ? { token } : { token, cuerpo });
  const crear = (ruta, cuerpo, token) => pedir('POST', ruta, cuerpo, token, [200, 201]);
  const filas = (r) => r.datos ?? r;

  // 1. Nombres visibles: administrador, empresa y sucursal.
  const yo = await pedir('GET', `/core/usuarios/${sesion.usuarioId}`);
  await pedir('PUT', `/core/usuarios/${yo.id}`, {
    nombre: NEGOCIO.administrador,
    version: yo.version,
  });
  const empresa = filas(await pedir('GET', '/core/empresas'))[0];
  await pedir('PUT', `/core/empresas/${empresa.id}`, {
    razonSocial: NEGOCIO.empresa,
    identificadorFiscal: empresa.identificadorFiscal,
    moneda: empresa.moneda,
    zonaHoraria: empresa.zonaHoraria,
    preciosConImpuesto: empresa.preciosConImpuesto,
    version: empresa.version,
  });
  const sucursal = filas(await pedir('GET', '/core/sucursales'))[0];
  await pedir('PUT', `/core/sucursales/${sucursal.id}`, {
    nombre: NEGOCIO.sucursal,
    zonaHoraria: sucursal.zonaHoraria,
    version: sucursal.version,
  });

  // 2. Personas, cada una con una copia de su rol de origen.
  const base = { admin, empresaId: empresa.id };
  const roles = {
    cajero: 'Cajero',
    cajero2: 'Cajero',
    supervisor: 'Administrador de empresa',
    vendedor: 'Vendedor',
    almacenista: 'Almacenista',
    comprador: 'Comprador',
  };
  const copias = new Map();
  const usuarios = {};
  for (const [quien, origen] of Object.entries(roles)) {
    if (!copias.has(origen)) {
      const nombre = origen === 'Administrador de empresa' ? 'Encargado' : origen;
      copias.set(origen, await copiaDeRol(c, base, origen, `${nombre} de sucursal`));
    }
    const p = datos.personal[quien];
    usuarios[quien] = await usuarioConClave(
      c,
      admin,
      empresa.id,
      p.acceso,
      p.nombre,
      copias.get(origen).id,
    );
  }

  // 3. Cajas, motivos, unidades, impuesto, lista y almacenes.
  const cajas = [];
  for (const caja of datos.cajas) cajas.push(await crear('/pos/cajas', caja));
  const motivos = {};
  for (const m of datos.motivos) motivos[m.clave] = await crear('/core/catalogos/motivos', m);
  const unidades = {};
  for (const u of datos.unidades)
    unidades[u.clave] = await crear('/cat/unidades', { clave: u.clave, nombre: u.nombre });
  const impuesto = await crear('/cat/impuestos', datos.impuesto);
  const lista = await crear('/cat/listas-precio', { ...datos.lista, impuestoIncluido: true });
  const almacen = await crear('/inv/almacenes', {
    clave: 'PISO',
    nombre: datos.almacenes.piso,
    tipo: 'vendible',
  });
  await crear('/inv/almacenes', {
    clave: 'BODEGA',
    nombre: datos.almacenes.bodega,
    tipo: 'vendible',
  });
  await pedir('PUT', '/core/parametros/ven.almacen_venta', {
    nivel: 'sucursal',
    valor: almacen.id,
  });
  await pedir('PUT', '/core/parametros/ven.lista_precio_por_omision', {
    nivel: 'empresa',
    valor: lista.id,
  });

  // 4. Productos con precio y existencia.
  const productos = [];
  for (const p of datos.productos) {
    const concepto = await crear('/cat/conceptos', {
      tipo: 'producto',
      codigo: p.codigo,
      nombre: p.nombre,
      unidadMedidaId: unidades[p.unidad].id,
      impuestoIds: [impuesto.id],
    });
    await crear('/cat/precios', {
      conceptoId: concepto.id,
      listaPrecioId: lista.id,
      importe: p.precio,
    });
    await crear('/inv/movimientos', {
      tipo: 'entrada_ajuste',
      conceptoId: concepto.id,
      almacenId: almacen.id,
      cantidad: PIEZAS_POR_PRODUCTO,
      costoUnitario: p.costo,
      motivoId: motivos.AJU.id,
      observaciones: 'Carga inicial de existencias',
    });
    productos.push({ ...p, id: concepto.id });
  }

  // 5. Clientes (algunos con línea de crédito) y proveedores.
  const tercero = (t, i, rol) =>
    crear('/ter/terceros', {
      tipoPersona: t.tipoPersona,
      nombre: t.nombre,
      identificadorFiscal: rfcConDigitoEquivocado(i),
      telefono: telefono(i),
      roles: [rol],
      confirmaDistinto: true,
    });
  const clientes = [];
  for (const [i, t] of datos.clientes.entries()) clientes.push(await tercero(t, i, 'cliente'));
  const conCredito = clientes.slice(0, 5);
  for (const cliente of conCredito)
    await pedir('PUT', `/fin/creditos/${cliente.id}`, { limite: 20000, diasPlazo: 30 });
  const proveedores = [];
  for (const [i, nombre] of datos.proveedores.entries())
    proveedores.push(await tercero({ tipoPersona: 'moral', nombre }, 40 + i, 'proveedor'));

  // 6. Compras recibidas, una por proveedor.
  for (const [i, proveedor] of proveedores.entries()) {
    const lineas = productos.slice(i * 4, i * 4 + 4).map((p) => ({
      lineaId: randomUUID(),
      conceptoId: p.id,
      cantidad: 6,
      costoUnitario: p.costo,
    }));
    await crear('/com/compras', {
      compraId: randomUUID(),
      proveedorId: proveedor.id,
      documentoProveedor: `F-${2041 + i * 13}`,
      almacenId: almacen.id,
      lineas,
      recepcionInmediata: {
        recepcionId: randomUUID(),
        lineas: lineas.map((l) => ({
          recepcionLineaId: randomUUID(),
          compraLineaId: l.lineaId,
          cantidadRecibida: l.cantidad,
          cantidadDanada: 0,
        })),
      },
    });
  }

  // 7. Dos turnos con ventas; el primero se corta y el segundo queda abierto.
  const efectivo = filas(await pedir('GET', '/core/catalogos/formas-pago?pagina=1&tamano=50')).find(
    (f) => f.tipo === 'efectivo',
  ).clave;
  const turnos = [];
  for (const [n, quien] of ['cajero', 'cajero2'].entries()) {
    const u = usuarios[quien];
    const token = (await c.iniciarSesion(u.acceso, u.contrasena)).token;
    const fondo = 1500;
    const turno = await crear('/pos/turnos', { cajaId: cajas[n].id, fondoInicial: fondo }, token);
    let enCaja = cts(fondo);
    for (let v = 0; v < 8; v++) {
      const p = productos[(n * 8 + v) % productos.length];
      const piezas = 1 + (v % 3);
      const total = (cts(p.precio) * piezas) / 100;
      await crear(
        '/pos/ventas',
        {
          documentoId: randomUUID(),
          lineas: [{ lineaId: randomUUID(), conceptoId: p.id, cantidad: piezas }],
          totalEsperado: total,
          aCredito: false,
          pagos: [{ pagoId: randomUUID(), formaPagoId: efectivo, importe: total }],
        },
        token,
      );
      enCaja += cts(total);
    }
    for (const [j, cliente] of conCredito.slice(n * 2, n * 2 + 2).entries()) {
      const p = productos[(20 + n * 2 + j) % productos.length];
      await crear(
        '/ven/documentos',
        {
          documentoId: randomUUID(),
          clienteId: cliente.id,
          lineas: [{ lineaId: randomUUID(), conceptoId: p.id, cantidad: 2 }],
          totalEsperado: (cts(p.precio) * 2) / 100,
          aCredito: true,
        },
        token,
      );
    }
    await crear(
      '/pos/cobros',
      {
        documentoTipo: 'fin.abono',
        documentoId: randomUUID(),
        pagos: [{ pagoId: randomUUID(), formaPagoId: efectivo, importe: 500 }],
        abono: { terceroId: conCredito[n * 2].id, excedente: 'saldoFavor' },
      },
      token,
    );
    enCaja += cts(500);
    if (n === 0) {
      const vigente = await pedir('GET', `/pos/turnos/${turno.id}`, undefined, token);
      await crear(
        `/pos/turnos/${turno.id}/corte`,
        {
          corteId: randomUUID(),
          version: vigente.version,
          declarado: [{ formaPagoId: efectivo, importe: enCaja / 100 }],
        },
        token,
      );
    }
    turnos.push(turno);
  }

  // 8. Un conteo abierto de algunos productos.
  await crear('/inv/conteos', {
    almacenId: almacen.id,
    tipo: 'ciclico',
    conceptoIds: productos.slice(0, 6).map((p) => p.id),
  });

  return {
    admin,
    claveAdmin,
    empresaId: empresa.id,
    ...usuarios,
    cajaId: cajas[0].id,
    caja2Id: cajas[1].id,
    turnoCerradoId: turnos[0].id,
    turnoAbiertoId: turnos[1].id,
    almacenId: almacen.id,
    listaId: lista.id,
    productos,
    clientes,
    proveedores,
  };
}
