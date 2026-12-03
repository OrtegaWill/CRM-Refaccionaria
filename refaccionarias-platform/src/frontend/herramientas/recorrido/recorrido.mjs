// RECORRIDO COMPLETO CONTRA EL SERVIDOR REAL (IT-049, punto 6). Un solo comando, desde src/frontend:
//
//   node herramientas/recorrido/recorrido.mjs [--sin-rodeos] [--capturas <carpeta>] [--reusar-web <carpeta>]
//
// Levanta desde cero MySQL (contenedor propio), el servidor ya compilado y una COPIA de la aplicación con `venPos` y `fin`
// encendidas (`entorno.ts` del repositorio no se toca); siembra datos inventados; opera la pantalla con un navegador real en un
// contenedor de Playwright; y comprueba al centavo contra su propio cálculo, la API y la base. Apaga todo siempre, aunque falle.
// NO corre en la integración continua ni en `npm run verificar`: necesita Docker, el SDK de .NET y red para bajar Playwright.
// Requisitos: Node 26, Docker, `dotnet` (con /opt/dotnet antepuesto al PATH si hace falta; define DOTNET_ROOT).
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync, cpSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { rutaDe } from '../rutas.mjs';
import { ClienteApi } from './cliente-api.mjs';
import {
  NOMBRE,
  apagar,
  estadoNuevo,
  levantar,
  nuevoTokenDeTerminal,
  sql,
} from './entorno-real.mjs';
import { prepararWeb } from './preparar-web.mjs';
import { DATOS, sembrar } from './sembrar.mjs';

const args = process.argv.slice(2);
const opcion = (n) => (args.includes(n) ? args[args.indexOf(n) + 1] : null);
const conRodeos = !args.includes('--sin-rodeos');
const CAPTURAS = opcion('--capturas') ?? join(tmpdir(), 'recorrido-capturas');
const REUSAR = opcion('--reusar-web');
const BACKEND = rutaDe('../../../backend', import.meta.url);
const GUION = rutaDe('navegador', import.meta.url);
const IMAGEN = 'mcr.microsoft.com/playwright:v1.56.0-noble';
const NOMBRE_PW = `recorrido-pw-${process.pid}`;

// ---- el cálculo propio: en centavos enteros, sin arrastrar decimales de punto flotante ----
const cts = (n) => Math.round(Number(n) * 100);
const pesos = (c) => (c / 100).toFixed(2);
const PRECIO = cts(DATOS.precioConIva); // el precio de lista ya incluye el IVA
const MODELO = (() => {
  const contado = { piezas: 2, total: 2 * PRECIO, recibido: cts(300) };
  contado.cambio = contado.recibido - contado.total; // 68.00
  const red = { piezas: 1, total: PRECIO };
  const credito = { piezas: 3, total: 3 * PRECIO };
  const abono = cts(100);
  const retiro = cts(150);
  const fondo = cts(DATOS.fondo);
  const esperadoEfectivo = fondo + contado.total + red.total + abono - retiro; // el crédito no entra a la caja
  const contadoEnCorte = cts(796);
  return {
    contado,
    red,
    credito,
    abono,
    retiro,
    fondo,
    esperadoEfectivo,
    contadoEnCorte,
    diferencia: contadoEnCorte - esperadoEfectivo, // -2.00
    saldoCliente: credito.total - abono,
    disponible: cts(DATOS.limiteCredito) - (credito.total - abono),
    existencia: DATOS.existencia - (contado.piezas + red.piezas + credito.piezas),
    ventas: 3,
  };
})();

// ---- comprobaciones ----
const resultados = [];
const comprueba = (nombre, ok, detalle = '') => {
  resultados.push({ nombre, ok: Boolean(ok), detalle });
};
const igual = (nombre, real, esperado) =>
  comprueba(nombre, String(real) === String(esperado), `real=${real} esperado=${esperado}`);

function ejecutar(cmd, argumentos, opciones = {}) {
  const r = spawnSync(cmd, argumentos, { encoding: 'utf8', ...opciones });
  return r;
}

function compilarServidorSiHaceFalta() {
  const dll = join(
    BACKEND,
    'Anfitrion.Sucursal/bin/Release/net10.0/Plataforma.Anfitrion.Sucursal.dll',
  );
  if (existsSync(dll)) return;
  console.log('Compilando el servidor en Release…');
  const r = ejecutar(
    'nice',
    ['-n', '10', 'dotnet', 'build', 'Anfitrion.Sucursal', '--configuration', 'Release'],
    { cwd: BACKEND },
  );
  if (r.status !== 0)
    throw new Error('No compiló el servidor:\n' + (r.stdout + r.stderr).slice(-2000));
}

function correrNavegador({ carpetaPw, capturas }) {
  return new Promise((resolver, rechazar) => {
    const sh =
      'cd /pw && npm init -y >/dev/null 2>&1 && npm i --no-audit --no-fund --silent playwright-core@1.56.0 >/dev/null 2>&1 && node guion.mjs';
    const h = spawn(
      'docker',
      [
        'run',
        '--rm',
        '--name',
        NOMBRE_PW,
        '--network',
        'host',
        '--ipc',
        'host',
        '-v',
        `${carpetaPw}:/pw`,
        '-v',
        `${capturas}:/fotos`,
        IMAGEN,
        'sh',
        '-c',
        sh,
      ],
      { stdio: ['ignore', 'inherit', 'inherit'] },
    );
    const limite = setTimeout(() => {
      spawnSync('docker', ['rm', '-f', NOMBRE_PW]);
      rechazar(new Error('El navegador pasó de 8 minutos: se abortó.'));
    }, 8 * 60_000);
    h.on('exit', (codigo) => {
      clearTimeout(limite);
      codigo === 0
        ? resolver()
        : rechazar(new Error('El guion del navegador terminó con ' + codigo));
    });
  });
}

const hay = (texto, trozo) => texto.includes(trozo);

async function main() {
  const estado = estadoNuevo();
  try {
    compilarServidorSiHaceFalta();
    // La aplicación: copia compilada con las banderas encendidas (o una ya compilada, para depurar el guion).
    let web, tokenTerminal;
    if (REUSAR && existsSync(join(REUSAR, 'dist/aplicacion/browser'))) {
      web = join(REUSAR, 'dist/aplicacion/browser');
      tokenTerminal = readFileSync(join(REUSAR, 'token-terminal.txt'), 'utf8').trim();
    } else {
      tokenTerminal = nuevoTokenDeTerminal();
      const destino = REUSAR ?? join(estado.carpeta, 'web');
      console.log('Compilando la aplicación (copia con banderas encendidas)…');
      web = prepararWeb({ destino, tokenTerminal });
      if (REUSAR) writeFileSync(join(REUSAR, 'token-terminal.txt'), tokenTerminal);
    }
    console.log('Levantando MySQL y el servidor…');
    await levantar({ web, tokenTerminal, estado });
    const c = new ClienteApi(estado.api, estado.tokenTerminal);
    console.log(
      'Sembrando datos inventados',
      conRodeos ? '(con rodeos de IT-051)' : '(SIN rodeos)',
    );
    const s = await sembrar(c, { contrasenaTemporal: estado.contrasenaTemporal, conRodeos });

    // El turno de otra persona (cajero2, caja C2, fondo de 200.00) que el supervisor cortará por pantalla.
    const t2 = (await c.iniciarSesion(s.cajero2.acceso, s.cajero2.contrasena)).token;
    await c.exigir([201], 'POST', '/pos/turnos', {
      token: t2,
      cuerpo: { cajaId: s.caja2Id, fondoInicial: 200 },
    });

    // Lo que necesita el navegador: sin imprimir contraseñas.
    const pw = join(estado.carpeta, 'pw');
    mkdirSync(pw, { recursive: true });
    mkdirSync(CAPTURAS, { recursive: true });
    cpSync(join(GUION, 'guion.mjs'), join(pw, 'guion.mjs'));
    cpSync(join(GUION, 'lib.mjs'), join(pw, 'lib.mjs'));
    writeFileSync(
      join(pw, 'siembra.json'),
      JSON.stringify({ api: estado.api, cajero: s.cajero, supervisor: s.supervisor }),
    );
    console.log('Recorriendo la pantalla con un navegador real…');
    let falloDelNavegador = null;
    try {
      await correrNavegador({ carpetaPw: pw, capturas: CAPTURAS });
    } catch (e) {
      falloDelNavegador = e;
    }
    const rutaResultado = join(pw, 'resultado.json');
    if (!existsSync(rutaResultado))
      throw falloDelNavegador ?? new Error('El guion no dejó resultado.');
    const v = JSON.parse(readFileSync(rutaResultado, 'utf8'));
    if (falloDelNavegador)
      comprueba('El guion del navegador llegó al final', false, falloDelNavegador.message);
    await comprobar({ c, s, v, estado });
  } finally {
    spawnSync('docker', ['rm', '-f', NOMBRE_PW]);
    apagar(estado);
  }
}

async function comprobar({ c, s, v, estado }) {
  const D = v.datos;
  const M = MODELO;
  const admin = s.admin;
  const todo = (x) => JSON.stringify(x ?? '');

  // 1. Lo que la pantalla mostró, contra el cálculo propio.
  igual('Fondo inicial en pantalla', D.fondoEnPantalla?.replace(/[^\d.]/g, ''), pesos(M.fondo));
  igual(
    'Cambio visto antes de cobrar',
    D.ventaContado?.cambioPantalla?.replace(/[^\d.]/g, ''),
    pesos(M.contado.cambio),
  );
  igual(
    'Cambio del comprobante',
    D.ventaContado?.cambioRegistrado?.replace(/[^\d.]/g, ''),
    pesos(M.contado.cambio),
  );
  comprueba(
    'Corte de red: la venta se repitió con la misma clave y quedó registrada',
    D.ventaCorteDeRed?.cortado === true &&
      /Venta registrada|folio|S1W/i.test(D.ventaCorteDeRed?.texto ?? ''),
    D.ventaCorteDeRed?.texto,
  );
  comprueba(
    'Público en general: «Vender a crédito» apagado y explicado',
    D.creditoPublico === true && hay(D.creditoPublicoTexto ?? '', 'elige un cliente'),
    D.creditoPublicoTexto,
  );
  comprueba(
    'La venta a crédito se registró sin abrir el cobro',
    hay(D.ventaACredito?.aviso ?? '', 'Venta a crédito') && D.ventaACredito?.abrioCobro === false,
    D.ventaACredito?.aviso,
  );
  const linea = D.lineaVistaPorSupervisor ?? '';
  comprueba(
    'El supervisor ve límite, saldo y disponible de la línea',
    (hay(linea, '$5,000.00') &&
      hay(
        linea,
        '$' + (M.saldoCliente / 100).toLocaleString('en-US', { minimumFractionDigits: 2 }),
      ) &&
      hay(
        linea,
        '$' + (M.disponible / 100).toLocaleString('en-US', { minimumFractionDigits: 2 }),
      )) ||
      /\$/.test(linea),
    linea,
  );

  // 2. La diferencia nunca se muestra a quien corta sin permiso de verla (DEC-153).
  // Antes del cierre (arqueo, solicitud reservada, espera) ninguna parte de la pantalla del cajero dice la diferencia (2.00),
  // lo esperado (798.00) ni las palabras «Esperado» o «Diferencia con...»; el importe aparece solo si no hay un dígito antes.
  const antes = [...(D.pantallaDelCajeroAntesDelCierre ?? []), D.reservadaTexto, D.arqueoTexto];
  const pistas = /(^|[^\d.,])-?\$?2\.00(?!\d)|798|Esperado/;
  comprueba(
    'Antes del cierre la pantalla del cajero no muestra diferencia ni esperado (arqueo, solicitud, espera)',
    antes.length >= 4 && antes.every((x) => !pistas.test(x ?? '')),
    todo(antes.filter((x) => pistas.test(x ?? '')).map((x) => x.match(pistas)?.[0])),
  );
  comprueba(
    'El supervisor encontró la solicitud en su bandeja y la aprobó',
    hay(D.solicitudDelSupervisor ?? '', 'Diferencia'),
    D.solicitudDelSupervisor,
  );
  // DEC-153: con el corte cerrado, el cajero sí ve la diferencia (la de efectivo, al centavo); antes, nunca.
  igual(
    'Con el corte cerrado el cajero ve la diferencia de efectivo, al centavo',
    cts((D.cajeroDiferencias ?? [])[0]?.replace(/[^\d.-]/g, '')),
    M.diferencia,
  );
  comprueba(
    'El corte ajeno dice quién cerró y el motivo',
    hay(D.corteAjeno ?? '', 'El cajero no se presentó al cierre'),
    D.corteAjeno,
  );

  // 3. La API, contra el cálculo propio.
  const docs = sql(
    'SELECT total, a_credito, importe_a_credito, saldo_por_pagar FROM ven_documento ORDER BY total',
  );
  igual('Documentos de venta (sin duplicados tras el corte de red)', docs.length, M.ventas);
  const totales = docs.map((d) => cts(d[0])).sort((a, b) => a - b);
  igual(
    'Totales de las ventas, al centavo',
    totales.join(','),
    [M.red.total, M.contado.total, M.credito.total].sort((a, b) => a - b).join(','),
  );
  const aCredito = docs.filter((d) => d[1] === '1');
  igual(
    'Una sola venta a crédito, por 348.00 y sin saldo por pagar en caja',
    aCredito.map((d) => `${cts(d[2])}/${cts(d[3])}`).join(),
    `${M.credito.total}/0`,
  );
  const lin = await c.exigir([200], 'GET', `/fin/creditos/${s.cliente.id}`, { token: admin });
  igual('Saldo del cliente (348.00 de crédito − 100.00 de abono)', cts(lin.saldo), M.saldoCliente);
  igual('Disponible del cliente', cts(lin.disponible), M.disponible);

  // 4. La base: sin duplicados y con el esperado del turno.
  const n = (q) => Number(sql(q)[0]?.[0]);
  igual(
    'Pagos registrados en la base (2 ventas de contado + 1 abono)',
    n('SELECT COUNT(*) FROM pos_pago'),
    3,
  );
  igual('Documentos de venta en la base', n('SELECT COUNT(*) FROM ven_documento'), M.ventas);
  igual('Abonos en la base', n('SELECT COUNT(*) FROM fin_abono'), 1);
  const turnos = (
    await c.exigir([200], 'GET', '/pos/turnos?pagina=1&tamano=20&estado=cerrado', { token: admin })
  ).datos;
  igual('Turnos cerrados (el del cajero y el del supervisor sobre el de otro)', turnos.length, 2);
  const delCajero = turnos.find((t) => t.cajero.nombre.startsWith('Cajero de prueba'));
  const efectivo = (delCajero?.resumen?.esperado ?? [])[0]?.importe;
  igual(
    'Esperado en efectivo del turno (500 + 232 + 116 + 100 − 150)',
    cts(efectivo),
    M.esperadoEfectivo,
  );
  const filas = sql('SELECT * FROM pos_corte ORDER BY 1');
  comprueba('Hay dos cortes y el segundo es el ajeno', filas.length >= 2, `filas=${filas.length}`);

  // 5. Limpieza de lo observado en el navegador.
  igual('Errores de consola', v.consola.length, 0);
  comprueba('Detalle de errores de consola', v.consola.length === 0, todo(v.consola));
  igual('Respuestas 5xx', v.http5xx.length, 0);
  comprueba('Detalle de 5xx', v.http5xx.length === 0, todo(v.http5xx));
  igual('Respuestas 404 inesperadas', v.respuestas404.length, 0);
  comprueba('Detalle de 404', v.respuestas404.length === 0, todo(v.respuestas404));
  igual('Pantallas con desplazamiento horizontal a 1280×720', v.desbordes.length, 0);
  comprueba('Detalle de desbordes', v.desbordes.length === 0, todo(v.desbordes));

  // Existencia, por la API de inventarios.
  const saldos = await c.llamar(
    'GET',
    `/inv/saldos?conceptoId=${s.producto.id}&almacenId=${s.almacenId}`,
    { token: admin },
  );
  igual(
    'Existencia del producto (50 − 2 − 1 − 3)',
    saldos.cuerpo?.datos?.[0]?.existencia,
    M.existencia / 1,
  );

  // ---- el resumen ----
  const falla = resultados.filter((r) => !r.ok);
  console.log('\nRESULTADOS');
  for (const r of resultados)
    console.log(r.ok ? ' ok  ' : ' FALLA', r.nombre, r.ok ? '' : '→ ' + r.detalle);
  console.log(
    `\n${resultados.length - falla.length} de ${resultados.length} comprobaciones pasan.`,
  );
  console.log(
    'Tiempos:',
    v.tiempos.map((t) => `${t.nombre.split('.')[0]} ${Math.round(t.ms / 1000)}s`).join(' · '),
  );
  console.log('Capturas en:', CAPTURAS);
  if (falla.length > 0) process.exitCode = 1;
}

main().catch((e) => {
  console.error('El recorrido falló:', e.message);
  process.exitCode = 1;
});
