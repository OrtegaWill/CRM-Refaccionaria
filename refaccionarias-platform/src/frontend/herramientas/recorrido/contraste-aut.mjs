// CONTRASTE DE TIPOS DE AUT (IT-054, punto 1): levanta el entorno real, siembra, carga y activa un paquete inventado, llama a las
// rutas de AUT y vuelca las respuestas reales en una carpeta para compararlas con `bibliotecas/nucleo/automotriz`.
//   node herramientas/recorrido/contraste-aut.mjs <carpeta-de-salida>
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { ClienteApi } from './cliente-api.mjs';
import { apagar, estadoNuevo, levantar } from './entorno-real.mjs';
import { sembrar, usuarioConRol } from './sembrar.mjs';
import {
  PRODUCTOS,
  crearProductos,
  marcarSustituidos,
  crearUnidad,
  seccionesGrandes,
  seccionesConErrores,
  seccionesSanas,
  zip,
} from './datos-aut.mjs';

const salida = process.argv[2];
mkdirSync(salida, { recursive: true });
const estado = estadoNuevo();
try {
  await levantar({ estado });
  const c = new ClienteApi(estado.api, estado.tokenTerminal);
  const s = await sembrar(c, { contrasenaTemporal: estado.contrasenaTemporal });
  await crearProductos(c, s, s.motivoInvId, s.unidadId, s.ivaId);
  const t = s.admin;
  const vuelca = async (nombre, metodo, ruta, opciones = {}) => {
    const r = await c.llamar(metodo, ruta, { token: t, ...opciones });
    writeFileSync(
      join(salida, nombre + '.json'),
      JSON.stringify({ metodo, ruta, estado: r.estado, cuerpo: r.cuerpo ?? r.texto }, null, 1),
    );
    return r;
  };
  const subir = async (nombre, secciones, numero) => {
    const r = await c.subir('/aut/versiones', {
      token: t,
      archivo: zip(secciones),
      nombre: 'paquete.zip',
      campos: { numero },
    });
    writeFileSync(
      join(salida, nombre + '.json'),
      JSON.stringify({ estado: r.estado, cuerpo: r.cuerpo ?? r.texto }, null, 1),
    );
    return r;
  };
  const e = await subir('v-cargar-con-errores', seccionesConErrores(), 1);
  await vuelca('v-detalle-con-errores', 'GET', `/aut/versiones/${e.cuerpo.id}?pagina=1&tamano=20`);
  const ok = await subir('v-cargar-sana', seccionesSanas(), 2);
  await vuelca('v-lista', 'GET', '/aut/versiones?pagina=1&tamano=20');
  await vuelca('v-activar', 'POST', `/aut/versiones/${ok.cuerpo.id}/activar`, {
    cuerpo: { version: ok.cuerpo.version },
  });
  await vuelca('v-detalle-activa', 'GET', `/aut/versiones/${ok.cuerpo.id}?pagina=1&tamano=20`);
  await marcarSustituidos(c, s, s.producto);
  const marcas = await vuelca('nav-marcas', 'GET', '/aut/vehiculos/marcas?pagina=1&tamano=20');
  const marca = marcas.cuerpo.datos[0];
  const modelos = await vuelca(
    'nav-modelos',
    'GET',
    `/aut/vehiculos/modelos?pagina=1&tamano=20&marcaId=${marca.id}`,
  );
  const m1 = modelos.cuerpo.datos.find((m) => m.nombre === 'Modelo Uno');
  const confs = await vuelca(
    'nav-configuraciones',
    'GET',
    `/aut/vehiculos/configuraciones?pagina=1&tamano=20&modeloId=${m1.id}`,
  );
  const conMotor = confs.cuerpo.datos.find((x) => x.motor);
  const sinMotor = confs.cuerpo.datos.find((x) => !x.motor);
  const tipos = await vuelca('nav-tipos-parte', 'GET', '/aut/tipos-parte?pagina=1&tamano=50');
  const filtro = tipos.cuerpo.datos.find((x) => x.clave === 'FILTRO');
  await vuelca('nav-partes-referencia', 'GET', '/aut/partes-referencia?pagina=1&tamano=20');
  const lp = `listaPrecioId=${s.listaId}`;
  const B = (n, q) => vuelca('busq-' + n, 'GET', `/aut/busqueda?pagina=1&tamano=20&${q}`);
  await B('alterno', `q=ALT9981X&${lp}`);
  await B('equivalente', `q=BAL200B&${lp}`);
  await B('sustituida', `q=BAL-050&${lp}`);
  await B('sustituido', `q=BAL050&${lp}`);
  await B('texto', `q=balata&${lp}`);
  await B('vacia', `q=ZZZ-NO-EXISTE&${lp}`);
  await B('sin-criterio', '');
  await B('vehiculo-motor', `q=balata&configuracionId=${conMotor.id}&${lp}`);
  await B('vehiculo-sin-motor-balata', `q=balata&configuracionId=${sinMotor.id}&${lp}`);
  await B(
    'vehiculo-sin-motor-filtro',
    `q=filtro&configuracionId=${sinMotor.id}&tipoParteId=${filtro.id}&${lp}`,
  );
  await B('sin-lista', 'q=ALT9981X');
  await B('amplia', `q=BAL&amplia=true&${lp}`);
  await vuelca(
    'partes-vehiculo',
    'GET',
    `/aut/configuraciones/${conMotor.id}/partes?pagina=1&tamano=20&${lp}`,
  );
  await vuelca(
    'partes-vehiculo-sin-motor',
    'GET',
    `/aut/configuraciones/${sinMotor.id}/partes?pagina=1&tamano=20&${lp}`,
  );
  await vuelca(
    'partes-vehiculo-malo',
    'GET',
    `/aut/configuraciones/00000000-0000-7000-8000-000000000001/partes?pagina=1&tamano=20`,
  );
  const bal = (
    await c.exigir([200], 'GET', '/cat/conceptos?pagina=1&tamano=5&q=BAL-001', { token: t })
  ).datos[0];
  await vuelca('ficha', 'GET', `/aut/partes/${bal.id}/ficha?configuracionId=${conMotor.id}&${lp}`);
  await vuelca('ficha-sin-vehiculo', 'GET', `/aut/partes/${bal.id}/ficha`);
  const aEq = PRODUCTOS.find((p) => p.codigo === 'BAL-EQ1');
  await vuelca(
    'ficha-equivalente',
    'GET',
    `/aut/partes/${aEq.id}/ficha?configuracionId=${conMotor.id}&${lp}`,
  );
  const apl = await vuelca(
    'apl-lista',
    'GET',
    `/aut/aplicaciones?pagina=1&tamano=20&configuracionId=${conMotor.id}`,
  );
  await vuelca('apl-detalle', 'GET', `/aut/aplicaciones/${apl.cuerpo.datos[0].id}`);
  await vuelca('apl-revisar', 'POST', `/aut/aplicaciones/${apl.cuerpo.datos[0].id}/revisar`, {
    cuerpo: { nota: 'Revisada', version: apl.cuerpo.datos[0].version },
  });
  await vuelca(
    'apl-revisar-otra-vez',
    'POST',
    `/aut/aplicaciones/${apl.cuerpo.datos[0].id}/revisar`,
    { cuerpo: { version: apl.cuerpo.datos[0].version } },
  );
  const cruces = await vuelca('ref-lista', 'GET', '/aut/referencias-cruzadas?pagina=1&tamano=20');
  await vuelca('ref-crear', 'POST', '/aut/referencias-cruzadas', {
    cuerpo: {
      numeroOrigen: 'BAL-200-Z',
      numeroDestino: 'BAL-100-A',
      tipo: 'equivalente',
      fuente: 'Captura ficticia',
    },
  });
  await vuelca('ref-ciclo', 'POST', '/aut/referencias-cruzadas', {
    cuerpo: {
      numeroOrigen: 'BAL-100-A',
      numeroDestino: 'BAL-050',
      tipo: 'sustitucion',
      fuente: 'Captura ficticia',
    },
  });
  const vin = await vuelca('vin-lista', 'GET', '/aut/vinculos?pagina=1&tamano=20');
  await vuelca('vin-repetido', 'POST', '/aut/vinculos', {
    cuerpo: {
      conceptoId: vin.cuerpo.datos[0].conceptoId,
      parteReferenciaId: vin.cuerpo.datos[0].parteReferenciaId,
      tipoOpcion: 'original',
    },
  });
  await vuelca('alt-lista', 'GET', '/aut/numeros-alternos?pagina=1&tamano=20');
  await vuelca('alt-vacio', 'POST', '/aut/numeros-alternos', {
    cuerpo: { conceptoId: bal.id, numero: '---' },
  });
  await vuelca('alt-crear', 'POST', '/aut/numeros-alternos', {
    cuerpo: { conceptoId: bal.id, numero: 'ALT-0002' },
  });
  const parte = (
    await c.exigir([200], 'GET', '/aut/partes-referencia?pagina=1&tamano=20', { token: t })
  ).datos[0];
  await vuelca('apl-crear-sin-motor', 'POST', '/aut/aplicaciones', {
    cuerpo: {
      parteReferenciaId: (
        await c.exigir([200], 'GET', '/aut/partes-referencia?pagina=1&tamano=20&q=FIL-300', {
          token: t,
        })
      ).datos[0].id,
      configuracionId: sinMotor.id,
      posicion: 'noAplica',
      lado: 'noAplica',
      fuente: 'Captura ficticia',
    },
  });
  await vuelca('apl-crear-lado-malo', 'POST', '/aut/aplicaciones', {
    cuerpo: {
      parteReferenciaId: parte.id,
      configuracionId: conMotor.id,
      posicion: 'arriba',
      lado: 'ambos',
      fuente: 'x',
    },
  });
  // Unidad de un cliente con vehículo.
  const unidad = await crearUnidad(c, s);
  {
    const uid = unidad.id;
    await vuelca('unidad-sin-vehiculo', 'GET', `/aut/unidades/${uid}/vehiculo`);
    await vuelca('unidad-asignar', 'PUT', `/aut/unidades/${uid}/vehiculo`, {
      cuerpo: { configuracionId: conMotor.id, numeroSerie: 'NS-FICTICIO-0001', placa: 'PLA-001' },
    });
    await vuelca('unidad-leer', 'GET', `/aut/unidades/${uid}/vehiculo`);
  }
  // Sin permisos de precio ni existencia.
  const sinPrecio = await usuarioConRol(c, t, s.empresaId, 'sinprecio', 'Consulta sin precio', [
    'cat.producto.consultar',
  ]);
  const tp = (await c.iniciarSesion(sinPrecio.acceso, sinPrecio.contrasena)).token;
  await vuelca('sinprecio-busqueda', 'GET', `/aut/busqueda?pagina=1&tamano=20&q=ALT9981X&${lp}`, {
    token: tp,
  });
  await vuelca('sinprecio-ficha', 'GET', `/aut/partes/${bal.id}/ficha?${lp}`, { token: tp });
  await vuelca('sinprecio-versiones', 'GET', '/aut/versiones?pagina=1&tamano=20', { token: tp });
  // Reintento con la misma clave de idempotencia (una respuesta repetida).
  const k = 'clave-repetida-0001';
  await vuelca('idem-1', 'POST', '/aut/numeros-alternos', {
    cuerpo: { conceptoId: bal.id, numero: 'ALT-0003' },
    clave: k,
  });
  await vuelca('idem-2', 'POST', '/aut/numeros-alternos', {
    cuerpo: { conceptoId: bal.id, numero: 'ALT-0003' },
    clave: k,
  });
  // Paquete grande: 202 con avance, y su progreso hasta quedar validada.
  const g = await subir('v-grande-202', seccionesGrandes(), 3);
  for (let i = 0; i < 40; i++) {
    const r = await vuelca(
      'v-grande-avance',
      'GET',
      `/aut/versiones/${g.cuerpo.id}?pagina=1&tamano=5`,
    );
    if (r.cuerpo.estado !== 'cargando') break;
    await new Promise((x) => setTimeout(x, 2000));
  }
  await vuelca('v-grande-activar-en-curso', 'POST', `/aut/versiones/${g.cuerpo.id}/descartar`, {
    cuerpo: { motivo: 'Prueba ficticia', version: 1 },
  });
  console.log('Volcado en', salida);
} finally {
  apagar(estado);
}
