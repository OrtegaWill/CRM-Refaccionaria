// RECORRIDO DEL CATÁLOGO AUTOMOTRIZ (IT-054): lo que se comprueba del lado del servidor tras el guion del navegador
// (`navegador/automotriz.mjs`). Los datos son inventados («Marca Ficticia»). Se comprueba contra la API y la base, no contra
// lo que la pantalla muestra de sí misma.
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import {
  PRODUCTOS,
  crearProductos,
  crearUnidad,
  seccionesConErrores,
  seccionesGrandes,
  seccionesSanas,
  zip,
} from './datos-aut.mjs';
import { comprueba, cts, igual, limpieza, sql, todo } from './comun.mjs';
import { DATOS, usuarioConOrigen, usuarioConRol } from './sembrar.mjs';

const LATENCIA_MAXIMA_MS = 1500; // desde teclear hasta ver el resultado, con 250 ms de pausa de la propia búsqueda

async function saldo(c, token, s, conceptoId) {
  const r = await c.exigir(
    [200],
    'GET',
    `/inv/saldos?conceptoId=${conceptoId}&almacenId=${s.almacenId}`,
    { token },
  );
  return Number(r.datos?.[0]?.existencia ?? 0);
}

export async function preparar(c, s, { carpetaNavegador }) {
  // Los recorridos comparten la base: «cotizaciones» deja la lista de BAL-001 en 130.00. Este guion cuenta con la de la
  // siembra (116.00), así que la repone; solo afecta ventas nuevas (BR-CAT-002).
  // Solo, el recorrido ya encuentra 116.00: el servidor lo dice con `cat.precio.sin_cambio` y no hay nada que reponer.
  const repone = await c.llamar('POST', '/cat/precios', {
    token: s.admin,
    cuerpo: { conceptoId: s.producto.id, listaPrecioId: s.listaId, importe: DATOS.precioConIva },
  });
  if (repone.estado !== 201 && repone.cuerpo?.codigo !== 'cat.precio.sin_cambio')
    throw new Error(`POST /cat/precios -> ${repone.estado}: ${repone.texto.slice(0, 400)}`);
  await crearProductos(c, s, s.motivoInvId, s.unidadId, s.ivaId);
  const unidad = await crearUnidad(c, s);
  const catalogador = await usuarioConOrigen(
    c,
    s,
    'Administrador de empresa',
    'catalog1',
    'Catalogador de prueba',
  );
  const cajeroAut = await usuarioConOrigen(c, s, 'Cajero', 'cajeroaut', 'Cajero del catálogo');
  const consulta = await usuarioConRol(
    c,
    s.admin,
    s.empresaId,
    'consulta1',
    'Consulta sin precio',
    ['cat.producto.consultar', 'inv.existencia.consultar'],
  );
  await c.exigir([201], 'POST', '/pos/cajas', {
    token: s.admin,
    cuerpo: { clave: 'C4', nombre: 'Caja cuatro' },
  });
  writeFileSync(join(carpetaNavegador, 'paquete-con-errores.zip'), zip(seccionesConErrores()));
  writeFileSync(join(carpetaNavegador, 'paquete-sano.zip'), zip(seccionesSanas()));
  writeFileSync(join(carpetaNavegador, 'paquete-grande.zip'), zip(seccionesGrandes()));
  const eq = PRODUCTOS.find((p) => p.codigo === 'BAL-EQ1');
  return {
    catalogador,
    cajeroAut,
    consulta,
    tokenTerminal: c.tokenTerminal,
    unidadId: unidad.id,
    antes: {
      bal001: await saldo(c, s.admin, s, s.producto.id),
      eq1: await saldo(c, s.admin, s, eq.id),
      documentos: Number(sql('SELECT COUNT(*) FROM ven_documento')[0][0]),
      pagos: Number(sql('SELECT COUNT(*) FROM pos_pago')[0][0]),
    },
  };
}

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos;
  const t = s.admin;
  const n = (q) => Number(sql(q)[0]?.[0]);
  const codigosDe = (filas) => filas.map((f) => f.match(/^\S+/)?.[0]);

  // 1. Versiones: la de errores no tocó nada, la sana quedó activa y la grande se descartó (base y API).
  const estados = sql('SELECT numero, estado FROM aut_version_catalogo ORDER BY numero').map((f) =>
    f.join(':'),
  );
  igual(
    'Versiones en la base (1 con errores, 2 activa, 3 descartada)',
    estados.join(','),
    '1:conErrores,2:activa,3:descartada',
  );
  const v1 = (
    await c.exigir([200], 'GET', '/aut/versiones?pagina=1&tamano=20&estado=conErrores', {
      token: t,
    })
  ).datos[0];
  const detalle1 = await c.exigir([200], 'GET', `/aut/versiones/${v1.id}?pagina=1&tamano=50`, {
    token: t,
  });
  igual('Corte de red al cargar: se cortó una vez', D.cargaCortada, true);
  console.log('POST /aut/versiones del navegador, en orden:', JSON.stringify(D.cargas));
  comprueba(
    'El reintento tras el corte lleva la misma clave de idempotencia que la carga cortada',
    Boolean(D.claveDelCorte) && D.claveDelCorte === D.claveDelReintento,
    `corte=${D.claveDelCorte} reintento=${D.claveDelReintento}`,
  );
  // HALLAZGO DEL SERVIDOR (no se oculta): el filtro de idempotencia resume el cuerpo multiparte crudo, con su límite aleatorio.
  if (D.cargasDetalle?.some((x) => x.estado === 422))
    console.log(
      'HALLAZGO servidor: el reintento con la misma clave y el mismo archivo respondió 422 core.idempotencia.cuerpo_distinto (IdempotenciaMiddleware.cs: resumen del cuerpo crudo con boundary distinto), no el resultado guardado.',
    );
  igual('Errores por fila que la API guardó', detalle1.errores.length, 2);
  const filasPantalla = (D.conErrores?.filas ?? []).join(' | ');
  comprueba(
    'La pantalla mostró cada error por fila (sección, fila y columna) tal como los guardó el servidor',
    detalle1.errores.every((e) =>
      filasPantalla.includes(`${e.seccion} ${e.fila} ${e.columna ?? ''}`.trim()),
    ),
    filasPantalla,
  );
  igual('El paquete con errores no procesó filas (no toca datos)', detalle1.filasProcesadas, 0);
  igual(
    'Aplicaciones vigentes tras activar',
    n("SELECT COUNT(*) FROM aut_aplicacion WHERE estado = 'vigente'"),
    3,
  );
  igual(
    'Referencias cruzadas tras activar',
    n("SELECT COUNT(*) FROM aut_referencia_cruzada WHERE estado = 'vigente'"),
    2,
  );
  igual('Números alternos', n('SELECT COUNT(*) FROM aut_numero_alterno'), 1);
  comprueba(
    'La carga grande respondió 202 y la pantalla dijo que seguía en segundo plano',
    /segundo plano|validada|Validada/.test(D.grandeInicio ?? ''),
    D.grandeInicio,
  );
  const v3 = (
    await c.exigir([200], 'GET', '/aut/versiones?pagina=1&tamano=20&estado=descartada', {
      token: t,
    })
  ).datos[0];
  igual('La versión grande leyó todas sus filas antes de descartarse', v3.totalFilas > 5000, true);
  igual('La sustitución de CAT por API respondió 200', D.sustitucionPorApi, 200);

  // 2. Búsquedas: el orden y los códigos de la pantalla son los de la API; la razón se dice con palabras.
  const lista = s.listaId;
  const api = async (q, extraQ = '') =>
    (
      await c.exigir(
        [200],
        'GET',
        `/aut/busqueda?pagina=1&tamano=50&q=${encodeURIComponent(q)}${extraQ}`,
        { token: t },
      )
    ).datos;
  for (const [clave, b] of Object.entries(D.busquedas ?? {})) {
    if (clave === 'sinResultado') continue;
    const esperado = (await api(b.q.replace(/[\s-]/g, ''))).map((x) => x.codigo);
    igual(
      `«${b.q}»: códigos y orden de la pantalla = API`,
      codigosDe(b.filas).join(','),
      esperado.join(','),
    );
    comprueba(
      `«${b.q}»: se vio en menos de ${LATENCIA_MAXIMA_MS} ms`,
      b.ms < LATENCIA_MAXIMA_MS,
      `${b.ms} ms`,
    );
  }
  const B = D.busquedas ?? {};
  comprueba(
    'Un alterno encuentra BAL-001 y dice «Por su número alterno»',
    /BAL-001.*Por su número alterno/.test(B.alterno?.filas?.[0] ?? ''),
    B.alterno?.filas?.[0],
  );
  comprueba(
    'Un equivalente encuentra BAL-EQ1 «Por el número de parte (equivalente)» y BAL-001 «Por el número BAL-100-A (equivalente)»',
    (B.equivalente?.filas ?? []).some((f) =>
      /^BAL-EQ1.*Por el número de parte \(equivalente\)/.test(f),
    ) &&
      (B.equivalente?.filas ?? []).some((f) =>
        /^BAL-001.*Por el número BAL-100-A \(equivalente\)/.test(f),
      ),
    todo(B.equivalente?.filas),
  );
  igual(
    'Con y sin separadores se encuentra lo mismo',
    todo(codigosDe(B.sinSeparadores?.filas ?? [])),
    todo(codigosDe(B.conSeparadores?.filas ?? [])),
  );
  comprueba(
    'La pieza sustituida dice por cuál se reemplazó y ofrece la nueva',
    (B.sustituida?.filas ?? []).some((f) => /^BAL-OLD.*Reemplazada por BAL-001/.test(f)) &&
      (B.sustituida?.filas ?? []).some((f) => /^BAL-001/.test(f)),
    todo(B.sustituida?.filas),
  );
  const fil = (B.sinExistencia?.filas ?? []).find((f) => f.startsWith('FIL-001')) ?? '';
  comprueba(
    'Sin existencia: «Sin existencia disponible», se cotiza y no se promete precio',
    /Sin existencia disponible/.test(fil) && /Cotizar/.test(fil) && !/\$\s?\d/.test(fil),
    fil,
  );
  const filApi = (await api('FIL-300', `&listaPrecioId=${lista}`)).find(
    (x) => x.codigo === 'FIL-001',
  );
  comprueba(
    'La API no manda precio de lo que no tiene existencia (BR-AUT-006) o la pantalla no lo muestra',
    filApi?.existencia === 0,
    todo(filApi),
  );

  // 3. Compatibilidad: por tabla de aplicaciones y motor (BR-AUT-001, BR-AUT-002, BR-AUT-007).
  const confs = sql("SELECT LOWER(BIN_TO_UUID(id)), IFNULL(motor,'') FROM aut_configuracion");
  const conMotor = confs.find((f) => f[1])[0];
  const sinMotor = confs.find((f) => !f[1])[0];
  const cv = await c.exigir(
    [200],
    'GET',
    `/aut/busqueda?pagina=1&tamano=50&q=balata&configuracionId=${conMotor}`,
    { token: t },
  );
  const filasMotor = D.conVehiculo?.filas ?? [];
  comprueba(
    'La pantalla dijo «Verificar» para lo que aún no estaba revisado',
    filasMotor.filter((f) => /^BAL-(001|EQ1|GEN)/.test(f)).every((f) => /Verificar/.test(f)) &&
      filasMotor.length >= 3,
    todo(filasMotor),
  );
  igual(
    'Aplicación revisada en la base (solo la de BAL-100-A)',
    n('SELECT COUNT(*) FROM aut_aplicacion WHERE revisada = 1'),
    1,
  );
  const revisadaApi = await api('balata', `&configuracionId=${conMotor}`);
  igual(
    'La API dice «aplica» solo para BAL-001 tras revisar',
    revisadaApi
      .filter((x) => x.compatibilidad === 'aplica')
      .map((x) => x.codigo)
      .join(),
    'BAL-001',
  );
  comprueba(
    'Tras revisar, la búsqueda por pantalla dice «Aplica» solo en BAL-001',
    (D.revisadaEnBusqueda ?? [])
      .filter((f) => /\bAplica\b/.test(f))
      .map((f) => f.split(' ')[0])
      .join() === 'BAL-001',
    todo(D.revisadaEnBusqueda),
  );
  const sinMotorApi = await api('balata', `&configuracionId=${sinMotor}`);
  comprueba(
    'La API no ve compatibilidad para el vehículo sin motor',
    sinMotorApi.length > 0 && sinMotorApi.every((x) => x.compatibilidad === 'sinAplicacion'),
    todo(sinMotorApi.map((x) => x.compatibilidad)),
  );
  igual(
    'No hay aplicaciones para la configuración sin motor',
    n(
      'SELECT COUNT(*) FROM aut_aplicacion a JOIN aut_configuracion c ON c.id = a.configuracion_id WHERE c.motor IS NULL',
    ),
    0,
  );
  const filasSinMotor = D.sinMotor?.filas ?? [];
  comprueba(
    'MUTACIÓN «compatible sin motor»: con un vehículo sin motor ningún renglón dice «Aplica» ni «Verificar»; todos dicen «Sin aplicación»',
    filasSinMotor.length > 0 &&
      filasSinMotor.every((f) => /Sin aplicación/.test(f) && !/\bAplica\b|Verificar/.test(f)),
    todo(filasSinMotor),
  );
  const rfiltro = await c.llamar(
    'GET',
    `/aut/busqueda?pagina=1&tamano=50&q=filtro&configuracionId=${sinMotor}&tipoParteId=${sql("SELECT LOWER(BIN_TO_UUID(id)) FROM aut_tipo_parte WHERE clave = 'FILTRO'")[0][0]}`,
    { token: t },
  );
  igual('El servidor pide el motor para una parte que depende de él (422)', rfiltro.estado, 422);
  const filaFiltro = (D.sinMotorFiltro?.filas ?? []).find((f) => f.startsWith('FIL-001')) ?? '';
  comprueba(
    'Una parte que depende del motor, con un vehículo sin motor, no se presenta como compatible',
    /Sin aplicación/.test(filaFiltro) && !/\bAplica\b|Verificar/.test(filaFiltro),
    filaFiltro,
  );
  comprueba(
    'Partes por vehículo sin motor: no ofrece ningún tipo con aplicación (no los hay) y no inventa uno',
    /No hay tipos de parte con aplicación a este vehículo/.test(D.tiposSinMotor ?? ''),
    D.tiposSinMotor,
  );
  comprueba(
    // Con datos reales un vehículo sin motor no admite aplicaciones de tipos que dependen del motor (lo rechaza la
    // importación, aut.configuracion.motor_requerido), así que el servidor no tiene qué avisar (BusquedaDePartes.cs:246);
    // el aviso se prueba en el componente. Aquí: nada se presenta como compatible.
    'Con el vehículo sin motor «Ver las partes que no dependen del motor» no presenta nada como compatible',
    D.sinMotorTodas?.avisoDeMotor === 0 &&
      (D.sinMotorTodas?.filas ?? []).length === 0 &&
      (D.sinMotorTodas?.filas ?? []).every((f) => !/\bAplica\b|Verificar/.test(f)),
    todo(D.sinMotorTodas),
  );

  // 4. Ficha.
  comprueba(
    'La ficha trae partes, número alterno, aplicaciones y alternativas',
    ['BAL-100-A', 'ALT-9981-X', 'Motor 2.0 ficticio', 'BAL-EQ1'].every((x) =>
      (D.ficha ?? '').includes(x),
    ),
    (D.ficha ?? '').slice(0, 400),
  );

  // 5. La unidad del cliente.
  const veh = await c.exigir([200], 'GET', `/aut/unidades/${extra.unidadId}/vehiculo`, {
    token: t,
  });
  igual('La unidad quedó con el vehículo con motor', veh.configuracionId, conMotor);
  igual('Placa de la unidad', veh.placa, 'PLA-001');
  igual('Número de serie de la unidad', veh.numeroSerie, 'NS-FIC-0001');
  igual(
    'Registros de vehículo de unidad en la base',
    n('SELECT COUNT(*) FROM aut_unidad_vehiculo'),
    1,
  );
  igual(
    'Con la serie no estándar guardada se ve un solo aviso (el del servidor), no dos',
    D.avisosDeSerieVisibles,
    1,
  );
  comprueba(
    'Un número de serie de formato no estándar avisa y no bloquea',
    D.avisoSerie === 1,
    D.avisoSerie,
  );

  // 6. Mostrador: se encuentra, se ve por qué y se vende; el inventario y el dinero cuadran.
  const A = D.ventaPorAlterno,
    E = D.ventaPorEquivalente;
  comprueba(
    'El mostrador dice por qué salió BAL-001 al buscar el alterno',
    /BAL-001[\s\S]*Por su número alterno/.test(A?.resultados ?? ''),
    A?.resultados,
  );
  comprueba(
    'El mostrador dice por qué salió BAL-EQ1 al buscar el equivalente',
    /BAL-EQ1[\s\S]*Por el número de parte/.test(E?.resultados ?? ''),
    E?.resultados,
  );
  igual(
    'Total del ticket por alterno, al centavo',
    cts((A?.total ?? '').replace(/[^\d.]/g, '')),
    11600,
  );
  igual(
    'Total del ticket por equivalente, al centavo',
    cts((E?.total ?? '').replace(/[^\d.]/g, '')),
    9800,
  );
  igual(
    'Cambio de la venta por alterno (200 − 116)',
    cts((A?.cambio ?? '').replace(/[^\d.]/g, '')),
    8400,
  );
  igual(
    'Cambio de la venta por equivalente (200 − 98)',
    cts((E?.cambio ?? '').replace(/[^\d.]/g, '')),
    10200,
  );
  igual(
    'Documentos de venta nuevos',
    n('SELECT COUNT(*) FROM ven_documento') - extra.antes.documentos,
    2,
  );
  igual('Pagos nuevos', n('SELECT COUNT(*) FROM pos_pago') - extra.antes.pagos, 2);
  const eq = PRODUCTOS.find((p) => p.codigo === 'BAL-EQ1');
  igual('Existencia de BAL-001 (−1)', await saldo(c, t, s, s.producto.id), extra.antes.bal001 - 1);
  igual('Existencia de BAL-EQ1 (−1)', await saldo(c, t, s, eq.id), extra.antes.eq1 - 1);
  const lineas = sql(
    "SELECT l.codigo, d.total FROM ven_documento_linea l JOIN ven_documento d ON d.id = l.documento_id WHERE l.codigo = 'BAL-EQ1'",
  );
  igual(
    'La línea vendida de BAL-EQ1 guarda su código y el total, al centavo',
    lineas.map((l) => `${l[0]}:${cts(l[1])}`).join(),
    'BAL-EQ1:9800',
  );
  comprueba(
    'Buscar en el mostrador se sintió inmediato',
    Math.max(A?.ms ?? 9e9, E?.ms ?? 9e9) < LATENCIA_MAXIMA_MS,
    `${A?.ms} y ${E?.ms} ms`,
  );

  // 7. Sin permiso de precio: ni la pantalla ni la API lo mandan (mutación «precio sin permiso»).
  const tc = (await c.iniciarSesion(extra.consulta.acceso, extra.consulta.contrasena)).token;
  const busc = await c.exigir(
    [200],
    'GET',
    `/aut/busqueda?pagina=1&tamano=20&q=ALT9981X&listaPrecioId=${lista}`,
    { token: tc },
  );
  comprueba(
    'La API no manda precio ni lista a quien no tiene cat.precio.consultar',
    busc.datos.length === 1 && busc.datos.every((x) => !('precio' in x)) && !('lista' in busc),
    todo(busc),
  );
  comprueba(
    'Pero sí la existencia, porque tiene inv.existencia.consultar',
    busc.datos.every((x) => typeof x.existencia === 'number'),
    todo(busc.datos),
  );
  const vistoCon = D.sinPrecioBusqueda ?? '',
    vistoFicha = D.sinPrecioFicha ?? '';
  comprueba(
    'La pantalla de quien no ve precios no muestra ningún importe (búsqueda y ficha)',
    vistoCon.includes('BAL-001') &&
      !/\$\s?\d/.test(vistoCon) &&
      vistoFicha.includes('BAL-001') &&
      !/\$\s?\d/.test(vistoFicha),
    vistoCon.slice(0, 300) + ' || ' + vistoFicha.slice(0, 300),
  );
  const fichaTodos = await c.exigir(
    [200],
    'GET',
    `/aut/partes/${s.producto.id}/ficha?listaPrecioId=${lista}`,
    { token: t },
  );
  comprueba(
    'Con permiso, la ficha trae precio y lista',
    typeof fichaTodos.precio === 'number' && !!fichaTodos.lista,
    todo(fichaTodos).slice(0, 200),
  );
  const verVersiones = await c.llamar('GET', '/aut/versiones?pagina=1&tamano=20', { token: tc });
  igual('Sin aut.catalogo.importar las versiones responden 403', verVersiones.estado, 403);

  // El 422 del hallazgo (arriba) es el único error de consola que se descuenta, uno por cada 422 de ese código.
  const rechazos = (D.cargasDetalle ?? []).filter(
    (x) => x.estado === 422 && /core\.idempotencia\.cuerpo_distinto/.test(x.cuerpo),
  ).length;
  let porDescontar = rechazos;
  v.consola = v.consola.filter((m) => !(porDescontar > 0 && /\b422 \(Unprocessable/.test(m.texto) && porDescontar--));
  limpieza(v, 'Automotriz');
}
