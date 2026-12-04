// RECORRIDO DE FACTURACIÓN CONTRA EL SIMULADOR (IT-098; SPEC-FIS-001 §6.1): lo que se prepara y lo que se comprueba del lado del
// servidor tras el guion del navegador (`navegador/facturacion.mjs`). TODO es inventado: RFC y nombres de prueba, catálogos con unas
// pocas claves que solo sirven para pasar el esquema, certificado y llave generados al correr (con `openssl`, en la carpeta temporal
// del recorrido; nunca se versionan) y el simulador del proveedor de timbrado, que solo existe en la compilación Debug.
// El ambiente «simulado» no se puede elegir por la API ni por pantalla (candado 4): el emisor se inserta por SQL, como en las pruebas.
import { spawnSync } from 'node:child_process';
import { createHash, randomBytes, randomUUID } from 'node:crypto';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { crc32 } from 'node:zlib';
import { DATOS } from './sembrar.mjs';
import { comprueba, cts, igual, limpieza, sql } from './comun.mjs';

const EMISOR = { rfc: 'AAA010101AAA', nombre: 'EMPRESA INVENTADA', regimen: '601' };
const RECEPTOR = {
  rfc: 'BBB010101BBA',
  nombre: 'RECEPTOR INVENTADO',
  regimen: '601',
  cp: '06000',
  uso: 'G03',
};
const CONTRASENA_LLAVE = 'frase-inventada-' + randomBytes(8).toString('hex');
const PIEZAS = 2;

/** Variables del servidor propias de este recorrido: llave maestra desechable y el ZIP de catálogos inventados. */
export function entorno(estado) {
  const llave = join(estado.carpeta, 'datos-protegidos.clave');
  writeFileSync(llave, randomBytes(32), { mode: 0o600 });
  const zip = join(estado.carpeta, 'catalogos-inventados.zip');
  writeFileSync(zip, zipDeCatalogos());
  return {
    ajustes: {
      Plataforma__Secretos__ArchivoDeLlave: llave,
      Plataforma__Fiscal__CatalogosZip: zip,
    },
  };
}

/** El formato de `CargadorDeCatalogos`: `manifiesto.json` más un CSV por catálogo. Las descripciones son del recorrido. */
function zipDeCatalogos() {
  const base = ['clave', 'descripcion', 'vigente_desde', 'vigente_hasta'];
  const uno = (clave, desc, ...extra) => [clave, desc, '', '', ...extra];
  const catalogos = Object.fromEntries(
    [
      'c_FormaPago',
      'c_MetodoPago',
      'c_TipoDeComprobante',
      'c_Exportacion',
      'c_RegimenFiscal',
      'c_UsoCFDI',
      'c_ClaveProdServ',
      'c_ClaveUnidad',
      'c_ObjetoImp',
      'c_Impuesto',
      'c_TipoFactor',
      'c_TasaOCuota',
      'c_TipoRelacion',
      'c_Periodicidad',
      'c_Meses',
      'c_Moneda',
      'c_CodigoPostal',
    ].map((n) => [n, { atributos: [], filas: [uno('X-1', 'Valor inventado')] }]),
  );
  const pon = (n, filas, atributos = []) => (catalogos[n] = { atributos, filas });
  pon('c_RegimenFiscal', [uno('601', 'Régimen del recorrido', '0', '1')], ['fisica', 'moral']);
  pon(
    'c_UsoCFDI',
    [uno('G03', 'Uso del recorrido', '1', '1', '601')],
    ['fisica', 'moral', 'regimenes'],
  );
  pon('c_CodigoPostal', [uno('06000', 'Código del recorrido')]);
  pon('c_ClaveProdServ', [uno('01010101', 'Producto del recorrido')]);
  pon('c_ClaveUnidad', [uno('H87', 'Unidad del recorrido')]);
  pon('c_ObjetoImp', [uno('02', 'Objeto del recorrido')]);
  pon('c_Impuesto', [uno('002', 'Impuesto del recorrido')]);
  pon('c_TipoFactor', [uno('Tasa', 'Tasa'), uno('Exento', 'Exento')]);
  pon('c_FormaPago', [uno('01', 'Forma del recorrido')]);
  const sha = (b) => createHash('sha256').update(b).digest('hex').toUpperCase();
  const archivos = [];
  const manifiesto = [];
  for (const [nombre, { atributos, filas }] of Object.entries(catalogos)) {
    const csv = [
      base.concat(atributos).join(','),
      ...filas.map((f) => f.map((x) => `"${x}"`).join(',')),
    ];
    const datos = Buffer.from(csv.join('\n') + '\n');
    archivos.push([nombre + '.csv', datos]);
    manifiesto.push({
      catalogo: nombre,
      archivo: nombre + '.csv',
      filas: filas.length,
      sha256: sha(datos),
    });
  }
  archivos.push([
    'manifiesto.json',
    Buffer.from(
      JSON.stringify({
        archivoOriginal: 'catalogo-inventado.xls',
        sha256: sha(Buffer.from('recorrido-it098')),
        publicadoEn: '2026-11-20',
        catalogos: manifiesto,
      }),
    ),
  ]);
  return zip(archivos);
}

/** Un ZIP sin compresión, suficiente para el cargador (sin dependencias nuevas). */
function zip(archivos) {
  const locales = [];
  const centrales = [];
  let posicion = 0;
  for (const [nombre, datos] of archivos) {
    const n = Buffer.from(nombre);
    const comun = Buffer.alloc(26);
    comun.writeUInt16LE(20, 0); // versión; banderas, método y fecha quedan en cero
    comun.writeUInt16LE(0x21, 8); // 1980-01-01
    comun.writeUInt32LE(crc32(datos), 10);
    comun.writeUInt32LE(datos.length, 14);
    comun.writeUInt32LE(datos.length, 18);
    comun.writeUInt16LE(n.length, 22);
    const local = Buffer.concat([Buffer.from('504b0304', 'hex'), comun, n, datos]);
    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    comun.copy(central, 6);
    central.writeUInt32LE(posicion, 42);
    centrales.push(Buffer.concat([central, n]));
    locales.push(local);
    posicion += local.length;
  }
  const directorio = Buffer.concat(centrales);
  const fin = Buffer.alloc(22);
  fin.writeUInt32LE(0x06054b50, 0);
  fin.writeUInt16LE(archivos.length, 8);
  fin.writeUInt16LE(archivos.length, 10);
  fin.writeUInt32LE(directorio.length, 12);
  fin.writeUInt32LE(posicion, 16);
  return Buffer.concat([...locales, directorio, fin]);
}

/** Certificado y llave inventados (DER; la llave, PKCS#8 cifrada), con el RFC en 2.5.4.45 y el número de 20 dígitos en la serie. */
function certificado(carpeta) {
  mkdirSync(carpeta, { recursive: true });
  const r = (...a) => {
    const x = spawnSync('openssl', a, {
      encoding: 'utf8',
      env: { ...process.env, FRASE: CONTRASENA_LLAVE },
    });
    if (x.status !== 0) throw new Error('openssl falló: ' + x.stderr.slice(-500));
  };
  const pem = join(carpeta, 'llave.pem');
  r(
    'req',
    '-x509',
    '-newkey',
    'rsa:2048',
    '-sha256',
    '-days',
    '700',
    '-nodes',
    '-set_serial',
    '0x' + Buffer.from('30001000000500000001').toString('hex'),
    '-subj',
    `/O=${EMISOR.nombre}/x500UniqueIdentifier=${EMISOR.rfc} \\/ XXXX000000XXXXXX00`,
    '-keyout',
    pem,
    '-out',
    join(carpeta, 'inventado.cer'),
    '-outform',
    'DER',
  );
  r(
    'pkcs8',
    '-topk8',
    '-in',
    pem,
    '-outform',
    'DER',
    '-v2',
    'aes-256-cbc',
    '-v2prf',
    'hmacWithSHA256',
    '-passout',
    'env:FRASE',
    '-out',
    join(carpeta, 'inventado.key'),
  );
}

export async function preparar(c, s, { carpetaNavegador }) {
  const t = s.admin;
  certificado(join(carpetaNavegador, 'fis'));
  // Los catálogos se cargan al arrancar, en segundo plano.
  for (let i = 0; ; i++) {
    const r = await c.llamar('GET', '/fis/catalogos/c_RegimenFiscal', { token: t });
    if (r.estado === 200 && r.texto.includes('601')) break;
    if (i === 30) throw new Error('Los catálogos no se cargaron: ' + r.estado + ' ' + r.texto);
    await new Promise((x) => setTimeout(x, 1000));
  }
  const id = (x) => `UUID_TO_BIN('${x}')`;
  sql(
    `INSERT INTO fis_emisor (id, empresa_id, rfc, nombre, regimen_fiscal, ambiente, proveedor, creado_en) VALUES (UUID_TO_BIN(UUID()), ${id(s.empresaId)}, '${EMISOR.rfc}', '${EMISOR.nombre}', '${EMISOR.regimen}', 'simulado', 'simulado', UTC_TIMESTAMP(3))`,
  );
  const formas = (
    await c.exigir([200], 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', { token: t })
  ).datos;
  const efectivo = formas.find((f) => f.tipo === 'efectivo');
  // Correspondencias por la API (las rutas del producto).
  await c.exigir([200, 201], 'PUT', '/fis/claves-concepto', {
    token: t,
    cuerpo: {
      alcance: 'concepto',
      conceptoId: s.producto.id,
      claveProducto: '01010101',
      claveUnidad: 'H87',
      objetoImpuesto: '02',
    },
  });
  await c.exigir([200, 201], 'PUT', '/fis/impuestos', {
    token: t,
    cuerpo: {
      impuestoClave: 'IVA16',
      tasa: 16,
      impuestoSat: '002',
      tipoFactor: 'Tasa',
      tasaOCuota: 0.16,
    },
  });
  await c.exigir([200, 201], 'PUT', '/fis/formas-pago', {
    token: t,
    cuerpo: { origen: 'forma', formaClave: efectivo.clave, claveSat: '01' },
  });
  const sinDatos = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: {
      tipoPersona: 'moral',
      nombre: 'Cargas Ficticias sin Datos SA',
      roles: ['cliente'],
      confirmaDistinto: true,
    },
  });
  const tc = (await c.iniciarSesion(s.cajero.acceso, s.cajero.contrasena)).token;
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: tc,
    cuerpo: { cajaId: s.cajaId, fondoInicial: 500 },
  });
  const vender = async (clienteId) => {
    const documentoId = randomUUID();
    const total = PIEZAS * DATOS.precioConIva;
    await c.exigir([201], 'POST', '/pos/ventas', {
      token: tc,
      cuerpo: {
        documentoId,
        clienteId,
        lineas: [{ lineaId: randomUUID(), conceptoId: s.producto.id, cantidad: PIEZAS }],
        totalEsperado: total,
        aCredito: false,
        pagos: [{ pagoId: randomUUID(), formaPagoId: efectivo.clave, importe: total }],
      },
    });
    const d = await c.exigir([200], 'GET', `/ven/documentos/${documentoId}`, { token: tc });
    return { id: documentoId, folio: d.folio };
  };
  return {
    venta: await vender(s.cliente.id),
    ventaSinDatos: await vender(sinDatos.id),
    total: PIEZAS * DATOS.precioConIva,
    receptor: RECEPTOR,
    contrasenaLlave: CONTRASENA_LLAVE,
    movimientos: Number(sql('SELECT COUNT(*) FROM inv_movimiento')[0][0]),
  };
}

export async function comprobar({ c, s, v, extra, estado }) {
  const D = v.datos;
  const t = s.admin;
  igual('Preparación fiscal completa en pantalla', D.preparacionLista, true);
  comprueba(
    'Venta con factura: ya no se ofrece «Facturar»',
    D.botonesTrasFacturar === 0,
    D.botonesTrasFacturar,
  );
  comprueba(
    'Cliente sin datos fiscales: se avisa y la venta no se bloquea (BR-FIS-001)',
    /global/i.test(D.sinDatos ?? ''),
    D.sinDatos,
  );
  const filas = sql(
    'SELECT estado, ambiente, CONVERT(uuid USING utf8mb4), total, LOWER(BIN_TO_UUID(id)) FROM fis_comprobante',
  );
  igual('Comprobantes en la base', filas.length, 1);
  const [estadoC, ambiente, uuid, total, id] = filas[0] ?? [];
  igual('Estado del comprobante', estadoC, 'timbrado');
  igual('Ambiente del comprobante', ambiente, 'simulado');
  igual('Total del comprobante al centavo', cts(total), cts(extra.total));
  comprueba(
    'La pantalla mostró el folio fiscal guardado',
    (D.uuidPantalla ?? '').toLowerCase() === String(uuid).toLowerCase(),
    `${D.uuidPantalla} / ${uuid}`,
  );
  const cabeceras = { 'X-Dispositivo': estado.tokenTerminal, Authorization: `Bearer ${t}` };
  const bajar = async (que) => {
    const r = await fetch(`${estado.api}/fis/comprobantes/${id}/${que}`, { headers: cabeceras });
    return {
      estado: r.status,
      tipo: r.headers.get('content-type'),
      nombre: r.headers.get('content-disposition'),
      bytes: Buffer.from(await r.arrayBuffer()),
    };
  };
  const xml = await bajar('xml');
  const texto = xml.bytes.toString('utf8');
  igual('XML por la API', xml.estado, 200);
  for (const trozo of [
    'TimbreFiscalDigital',
    `Total="${extra.total.toFixed(2)}"`,
    `Rfc="${RECEPTOR.rfc}"`,
    `Rfc="${EMISOR.rfc}"`,
  ])
    comprueba(`El XML trae ${trozo}`, texto.includes(trozo), texto.slice(0, 400));
  for (const [donde, ruta] of [
    ['el diálogo de la venta', D.xmlDeVenta],
    ['la lista de facturas', D.xmlDeLista],
  ]) {
    let igualBytes = false;
    try {
      igualBytes = readFileSync(join(estado.carpeta, 'pw', ruta)).equals(xml.bytes);
    } catch {
      /* no se descargó */
    }
    comprueba(`El XML descargado desde ${donde} es idéntico al de la API`, igualBytes, ruta);
  }
  const pdf = await bajar('pdf');
  igual('PDF por la API', pdf.estado, 200);
  comprueba('El PDF es un PDF', pdf.bytes.subarray(0, 5).toString() === '%PDF-', pdf.tipo);
  comprueba(
    'El PDF se llama como el folio fiscal',
    (pdf.nombre ?? '').toLowerCase().includes(String(uuid).toLowerCase()),
    pdf.nombre,
  );
  const doc = await c.exigir([200], 'GET', `/fis/documentos/${extra.venta.id}`, { token: t });
  igual('La venta queda amparada', doc.amparado, true);
  // BR-FIS-002: otro comprobante para la misma venta no se crea.
  const venta = await c.exigir([200], 'GET', `/ven/documentos/${extra.venta.id}`, { token: t });
  const otra = await c.llamar('POST', '/fis/comprobantes', {
    token: t,
    cuerpo: {
      comprobanteId: randomUUID(),
      documentoId: extra.venta.id,
      usoCfdi: RECEPTOR.uso,
      formaPago: '01',
      versionDocumento: venta.version,
      versionReceptor: 1,
    },
  });
  comprueba(
    'BR-FIS-002: facturar otra vez la misma venta se rechaza o devuelve la existente',
    (otra.estado === 409 && otra.texto.includes('BR-FIS-002')) ||
      (otra.estado === 200 && otra.texto.includes(id)),
    `${otra.estado} ${otra.texto.slice(0, 200)}`,
  );
  igual('Sigue habiendo un solo comprobante', sql('SELECT COUNT(*) FROM fis_comprobante')[0][0], 1);
  igual(
    'Facturar no movió inventario',
    sql('SELECT COUNT(*) FROM inv_movimiento')[0][0],
    extra.movimientos,
  );
  // Lo aún no capturado responde 404 (lugar de expedición y datos fiscales del cliente) y la pantalla lo muestra vacío: se descuenta
  // solo eso; cualquier otro 404 sigue siendo falla.
  const sinCapturar = /\/fis\/(sucursal|receptores\/[0-9a-f-]{36})$/;
  limpieza({ ...v, respuestas404: v.respuestas404.filter((r) => !sinCapturar.test(r.url)) });
}
