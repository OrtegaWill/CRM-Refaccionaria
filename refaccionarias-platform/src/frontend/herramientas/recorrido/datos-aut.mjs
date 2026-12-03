// Datos INVENTADOS del catálogo automotriz para el recorrido `automotriz` (IT-054): marcas, modelos, motores y números de
// parte evidentemente ficticios. Genera el paquete ZIP con sus CSV (sin dependencias: ZIP "stored" escrito a mano) y crea
// los productos de CAT a los que se vinculan las partes.
import { crc32 } from 'node:zlib';

export const MARCA = 'Marca Ficticia';
export const MODELO1 = 'Modelo Uno';
export const MODELO2 = 'Modelo Dos';
export const MOTOR1 = 'Motor 2.0 ficticio';
export const MOTOR2 = 'Motor 3.0 ficticio';

/** Productos de CAT (código, nombre, precio con IVA, existencia): el de la siembra común (BAL-001) más tres. */
export const PRODUCTOS = [
  {
    codigo: 'BAL-EQ1',
    nombre: 'Balata equivalente de prueba',
    precio: 98.0,
    existencia: 20,
    costo: 30,
  },
  {
    codigo: 'FIL-001',
    nombre: 'Filtro de aceite de prueba',
    precio: 58.0,
    existencia: 0,
    costo: 20,
  },
  {
    codigo: 'BAL-OLD',
    nombre: 'Balata anterior de prueba',
    precio: 90.0,
    existencia: 5,
    costo: 25,
    sustituidoPor: 'BAL-001',
  },
  {
    codigo: 'BAL-GEN',
    nombre: 'Balata genérica de prueba',
    precio: 64.0,
    existencia: 12,
    costo: 22,
  },
];

const CSV = (filas) => filas.map((f) => f.join(',')).join('\n') + '\n';

/** Secciones del paquete sano. `BAL-001` es el producto de la siembra común; los demás, de `PRODUCTOS`. */
export function seccionesSanas() {
  return {
    marcas: CSV([
      ['clave', 'nombre'],
      ['MF', MARCA],
    ]),
    modelos: CSV([
      ['marca', 'clave', 'nombre'],
      ['MF', 'M1', MODELO1],
      ['MF', 'M2', MODELO2],
    ]),
    configuraciones: CSV([
      ['marca', 'modelo', 'anio', 'motor', 'region'],
      ['MF', 'M1', '2020', MOTOR1, 'MX'],
      ['MF', 'M1', '2020', '', 'MX'],
      ['MF', 'M2', '2021', MOTOR2, 'MX'],
    ]),
    tiposParte: CSV([
      ['clave', 'nombre', 'nivel', 'padre', 'dependeDeMotor'],
      ['FRENOS', 'Frenos', 'categoria', '', 'false'],
      ['BALATA', 'Balatas', 'tipo', 'FRENOS', 'false'],
      ['FILTRO', 'Filtros de aceite', 'tipo', '', 'true'],
    ]),
    partes: CSV([
      ['numero', 'tipoParte', 'marcaParte', 'descripcion'],
      ['BAL-100-A', 'BALATA', 'Marca Parte Ficticia', 'Balata delantera original ficticia'],
      ['BAL 200 B', 'BALATA', 'Otra Marca Ficticia', 'Balata equivalente ficticia'],
      ['BAL-050', 'BALATA', 'Marca Parte Ficticia', 'Balata anterior ficticia'],
      ['FIL-300', 'FILTRO', 'Marca Parte Ficticia', 'Filtro de aceite ficticio'],
    ]),
    aplicaciones: CSV([
      [
        'numeroParte',
        'marcaParte',
        'marca',
        'modelo',
        'anio',
        'motor',
        'region',
        'posicion',
        'lado',
        'fuente',
        'nota',
      ],
      [
        'BAL-100-A',
        'Marca Parte Ficticia',
        'MF',
        'M1',
        '2020',
        MOTOR1,
        'MX',
        'delantera',
        'ambos',
        'Catálogo ficticio',
        '',
      ],
      [
        'BAL 200 B',
        'Otra Marca Ficticia',
        'MF',
        'M1',
        '2020',
        MOTOR1,
        'MX',
        'delantera',
        'ambos',
        'Catálogo ficticio',
        '',
      ],
      [
        'FIL-300',
        'Marca Parte Ficticia',
        'MF',
        'M1',
        '2020',
        MOTOR1,
        'MX',
        'noAplica',
        'noAplica',
        'Catálogo ficticio',
        '',
      ],
    ]),
    referenciasCruzadas: CSV([
      ['numeroOrigen', 'numeroDestino', 'tipo', 'fuente', 'nota'],
      ['BAL-100-A', 'BAL 200 B', 'equivalente', 'Catálogo ficticio', ''],
      ['BAL-050', 'BAL-100-A', 'sustitucion', 'Catálogo ficticio', 'Reemplazada por la 100-A'],
    ]),
    vinculos: CSV([
      ['codigoConcepto', 'numeroParte', 'tipoOpcion', 'marcaParte'],
      ['BAL-001', 'BAL-100-A', 'original', 'Marca Parte Ficticia'],
      ['BAL-EQ1', 'BAL 200 B', 'equivalente', 'Otra Marca Ficticia'],
      ['BAL-GEN', 'BAL 200 B', 'generica', 'Otra Marca Ficticia'],
      ['FIL-001', 'FIL-300', 'original', 'Marca Parte Ficticia'],
      ['BAL-OLD', 'BAL-050', 'original', 'Marca Parte Ficticia'],
    ]),
    numerosAlternos: CSV([
      ['codigoConcepto', 'numero'],
      ['BAL-001', 'ALT-9981-X'],
    ]),
  };
}

/** El mismo paquete con dos errores por fila: una posición inválida y un modelo que no existe. */
export function seccionesConErrores() {
  const s = seccionesSanas();
  s.aplicaciones = s.aplicaciones
    .replace(
      'delantera,ambos,Catálogo ficticio,\nBAL 200',
      'arriba,ambos,Catálogo ficticio,\nBAL 200',
    )
    .replace('FIL-300,Marca Parte Ficticia,MF,M1', 'FIL-300,Marca Parte Ficticia,MF,M9');
  return s;
}

/** ZIP sin compresión (método 0) con un CSV por sección: suficiente y sin dependencias. */
export function zip(secciones) {
  const locales = [];
  const centrales = [];
  let desplazamiento = 0;
  for (const [nombre, contenido] of Object.entries(secciones)) {
    const n = Buffer.from(nombre + '.csv', 'utf8');
    const d = Buffer.from(contenido, 'utf8');
    const crc = crc32(d);
    const l = Buffer.alloc(30);
    l.writeUInt32LE(0x04034b50, 0);
    l.writeUInt16LE(20, 4);
    l.writeUInt16LE(0x0800, 6); // nombres en UTF-8
    l.writeUInt32LE(crc, 14);
    l.writeUInt32LE(d.length, 18);
    l.writeUInt32LE(d.length, 22);
    l.writeUInt16LE(n.length, 26);
    locales.push(l, n, d);
    const c = Buffer.alloc(46);
    c.writeUInt32LE(0x02014b50, 0);
    c.writeUInt16LE(20, 4);
    c.writeUInt16LE(20, 6);
    c.writeUInt16LE(0x0800, 8);
    c.writeUInt32LE(crc, 16);
    c.writeUInt32LE(d.length, 20);
    c.writeUInt32LE(d.length, 24);
    c.writeUInt16LE(n.length, 28);
    c.writeUInt32LE(desplazamiento, 42);
    centrales.push(c, n);
    desplazamiento += 30 + n.length + d.length;
  }
  const dirCentral = Buffer.concat(centrales);
  const fin = Buffer.alloc(22);
  fin.writeUInt32LE(0x06054b50, 0);
  fin.writeUInt16LE(Object.keys(secciones).length, 8);
  fin.writeUInt16LE(Object.keys(secciones).length, 10);
  fin.writeUInt32LE(dirCentral.length, 12);
  fin.writeUInt32LE(desplazamiento, 16);
  return Buffer.concat([...locales, dirCentral, fin]);
}

/** Crea los productos de CAT con precio y existencia (los de `PRODUCTOS`), con la unidad, el impuesto, la lista y el almacén de la siembra. */
export async function crearProductos(c, s, motivoInvId, unidadId, ivaId) {
  for (const p of PRODUCTOS) {
    const r = await c.exigir([201], 'POST', '/cat/conceptos', {
      token: s.admin,
      cuerpo: {
        tipo: 'producto',
        codigo: p.codigo,
        nombre: p.nombre,
        unidadMedidaId: unidadId,
        impuestoIds: [ivaId],
      },
    });
    await c.exigir([201], 'POST', '/cat/precios', {
      token: s.admin,
      cuerpo: { conceptoId: r.id, listaPrecioId: s.listaId, importe: p.precio },
    });
    if (p.existencia > 0)
      await c.exigir([201], 'POST', '/inv/movimientos', {
        token: s.admin,
        cuerpo: {
          tipo: 'entrada_ajuste',
          conceptoId: r.id,
          almacenId: s.almacenId,
          cantidad: p.existencia,
          costoUnitario: p.costo,
          motivoId: motivoInvId,
          observaciones: 'Existencia inicial',
        },
      });
    p.id = r.id;
    p.version = r.version;
  }
}

/** Una unidad (vehículo) del cliente de la siembra. Devuelve la unidad creada. */
export async function crearUnidad(c, s, identificador = 'UNIDAD-FIC-01') {
  const tipo = await c.exigir([201], 'POST', '/ter/tipos-unidad', {
    token: s.admin,
    cuerpo: { clave: 'CAMION', nombre: 'Camión', medidaUso: 'kilometros' },
  });
  return c.exigir([201], 'POST', '/ter/unidades', {
    token: s.admin,
    cuerpo: {
      tipoUnidadId: tipo.id,
      identificador,
      descripcion: 'Camión ficticio',
      propietarioId: s.cliente.id,
    },
  });
}

/** Un paquete grande (más filas que el límite de la carga inmediata, 5,000): el servidor responde 202 y la carga sigue en segundo plano. */
export function seccionesGrandes(filas = 5100) {
  const partes = [['numero', 'tipoParte']];
  for (let i = 1; i <= filas; i++) partes.push([`GRD-${String(i).padStart(5, '0')}`, 'BALATA']);
  return { ...seccionesSanas(), partes: CSV(partes) };
}

/** La pieza anterior queda «sustituida» por el producto de la siembra común (CAT lo sabe; AUT solo lo lee). Va DESPUÉS de activar el paquete: un producto sustituido ya no admite vínculos nuevos. */
export async function marcarSustituidos(c, s, conceptoBase) {
  for (const p of PRODUCTOS.filter((x) => x.sustituidoPor)) {
    const actual = await c.exigir([200], 'GET', `/cat/conceptos/${p.id}`, { token: s.admin });
    await c.exigir([200], 'PUT', `/cat/conceptos/${p.id}`, {
      token: s.admin,
      cuerpo: { estado: 'sustituido', sustitutoId: conceptoBase.id, version: actual.version },
    });
  }
}
