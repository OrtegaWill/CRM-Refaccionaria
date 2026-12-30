// RECORRIDOS COMPLETOS CONTRA EL SERVIDOR REAL (IT-049, IT-052). Un solo comando, desde src/frontend:
//
//   node herramientas/recorrido/recorrido.mjs [venta] [compras] [cotizaciones] [automotriz] [devoluciones] [menus] [reportes] [crm] [teclado] [sin-respuesta] [rediseno] [detalles-rediseno] | tienda (sola) | facturacion (sola) | anticipos (solo) | taller (solo) | taller-ejemplos (solo) | inventarios (solo) | pcs (solo) | equipo (solo) | movil (solo) | por-pagar (solo) | manual (solo) [--capitulo <m>[,<m>]] [--capturas <carpeta>] [--reusar-web <carpeta>]
//
// Para iterar sobre un guion sin pagar cada vez MySQL, servidor, siembra y compilación (IT-057): con `--reusar-web <carpeta>` y
//   --mantener          deja MySQL y el servidor vivos al terminar y guarda lo sembrado en `<carpeta>/entorno.json`
//   --reusar-entorno    usa ese MySQL y ese servidor y salta la siembra y la preparación (`<carpeta>/entorno.json`)
//   --recompilar-web    vuelve a compilar la aplicación en `<carpeta>` (el servidor sirve lo nuevo sin reiniciarse)
//   --fases 2,6,9       solo esas fases del guion de reportes (la lista de reportes se carga siempre)
//   --reportes a,b      en la fase 1, solo esos reportes
//   --apagar            apaga lo que `--mantener` dejó vivo y sale
// Con `--mantener` hay que definir RECORRIDO_NOMBRE (nombre del contenedor) y RECORRIDO_CLAVE_ROOT. El orquestador nunca detiene lo que no levantó.
//
//   Vueltas baratas del recorrido «tienda» (IT-062): `--entorno <carpeta>` deja encendido el entorno (MySQL, servidor y aplicación) y lo
//   reutiliza en la siguiente corrida; `--fases B,C` corre solo esas fases del guion (las anteriores ya quedaron hechas en ese entorno);
//   `--apagar` lo apaga al terminar. Sin `--entorno` todo nace y muere en la corrida, como siempre.
//
// `facturacion` (IT-098) también se pide sola: usa el simulador del proveedor de timbrado, que solo existe en la compilación
// Debug del servidor, y enciende `fis` en su copia de la aplicación. Necesita además `openssl` para el certificado inventado.
//
// `anticipos` (IT-104) se pide solo: parte de la siembra sin turnos y enciende `anticipos` en su copia de la aplicación.
//
// `taller` (IT-771) se pide solo: PI-TAL-01 de punta a punta y CP-TAL-54 en tableta.
//
// `taller-ejemplos` (IT-1203) se pide solo, como `taller`: el recorrido de ejemplo de SPEC-TAL-004 §14.1 por las pantallas.
// `inventarios` (IT-1229) se pide solo: conteo ciego, ajuste con autorización, traspaso entre almacenes A y B, resurtido y kardex,
// con sus propios almacenes, productos y personas; cada paso se compara con la API.
//
// `pcs` (IT-1072) se pide solo: Administración > PCs de punta a punta; enciende `pcConParDeClaves` en su copia y su navegador se
// activa como PC antes de entrar (con la bandera, los demás guiones no llegarían al inicio de sesión).
//
// `equipo` (IT-1075) se pide solo: las pantallas de entrada de una PC (sin identidad, activación, equipo no autorizado, PC rechazada a
// media sesión, módulo no admitido). Enciende `pcConParDeClaves` como `pcs` y su servidor abre además un punto HTTPS con un
// certificado inventado, para que el navegador presente certificados de cliente (necesita `openssl`).
// `movil` (IT-1128) se pide solo: capturas de `/autorizar-equipo` en iPhone, Android y tableta para la guía de móviles; enciende
// `pcConParDeClaves` en su copia y compila otra con la bandera apagada. Las capturas quedan en `<capturas>/guias/imagenes`.
// `por-pagar` (IT-1230) se pide solo: cuentas por pagar de punta a punta (documento por COM, programación, pago, rechazos, reversa
// autorizada y estado de cuenta) con su propio proveedor; aparte para que sus documentos no cuenten en las listas de los demás.
// `manual` (IT-1150) se pide solo: capturas del manual de usuario; en lugar de `sembrar.mjs` siembra `sembrar-manual.mjs` y
// descubre los capítulos `manual-<m>.mjs` (ver `manual.mjs`); `--capitulo a,b` elige cuáles.
//
// Sin nombres recorre todos, en ese orden. Levanta desde cero MySQL (contenedor propio), el servidor ya compilado y una COPIA de la
// aplicación con las banderas encendidas (`entorno.ts` del repositorio no se toca); siembra datos inventados una sola vez; opera
// la pantalla con un navegador real en un contenedor de Playwright; y comprueba al centavo contra su propio cálculo, la API y la
// base. Cada recorrido son dos archivos con el mismo nombre: `navegador/<nombre>.mjs` (el guion) y `<nombre>.mjs` (`preparar` y
// `comprobar`). Apaga todo siempre, aunque falle. NO corre en la integración continua ni en `npm run verificar`: necesita Docker,
// el SDK de .NET y red para bajar Playwright. Requisitos: Node 26, Docker, `dotnet` (con /opt/dotnet antepuesto al PATH si hace
// falta; define DOTNET_ROOT).
import { banderasDelRecorrido } from './banderas-recorrido.mjs';
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync, cpSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { rutaDe } from '../rutas.mjs';
import { ClienteApi } from './cliente-api.mjs';
import {
  NOMBRE,
  adoptarEntorno,
  apagar,
  apagarAdoptado,
  estadoNuevo,
  guardarEntorno,
  levantar,
  nuevoTokenDeTerminal,
} from './entorno-real.mjs';
import { prepararWeb } from './preparar-web.mjs';
import { comprueba, resumen } from './comun.mjs';
import { sembrar } from './sembrar.mjs';

const TODOS = [
  'venta',
  'compras',
  'cotizaciones',
  'automotriz',
  'devoluciones',
  'menus',
  'reportes',
  // IT-078: tras los demás, porque su cotización contaría en sus listas.
  'crm',
  // IT-305: después de todos; usan cajeros, cajas, productos y cliente propios, y sus ventas y abonos no cuentan en los de arriba.
  'teclado',
  'sin-respuesta',
  // Diseño 2026-12: al final, porque solo mira y filtra; así sus listas ya traen lo que dejaron los demás.
  'rediseno',
  // IT-1076: después del rediseño; siembra su propio mundo («Detalles…») y compara Inicio con la API en el mismo momento.
  'detalles-rediseno',
];
const args = process.argv.slice(2);
const opcion = (n) => (args.includes(n) ? args[args.indexOf(n) + 1] : null);
const opcionesConValor = [
  '--capturas',
  '--reusar-web',
  '--entorno',
  '--fases',
  '--reportes',
  '--capitulo',
];
const pedidos = args.filter(
  (a, i) => !a.startsWith('--') && !opcionesConValor.includes(args[i - 1]),
);
// `tienda` (IT-062) parte de una instalación vacía: se pide solo, sin la siembra por API de los demás.
const SOLO = 'tienda';
const FIS = 'facturacion';
const ANT = 'anticipos';
const TAL = 'taller';
const TEJ = 'taller-ejemplos';
const INV = 'inventarios';
const PCS = 'pcs';
const EQU = 'equipo';
const MOV = 'movil';
const PPG = 'por-pagar';
const APARTE = [SOLO, FIS, ANT, TAL, TEJ, INV, PCS, EQU, MOV, PPG, 'manual'];
const desconocidos = pedidos.filter((n) => !TODOS.includes(n) && !APARTE.includes(n));
if (desconocidos.length) {
  console.error(
    'Recorrido desconocido:',
    desconocidos.join(', '),
    '| los hay:',
    [...TODOS, ...APARTE].join(', '),
  );
  process.exit(2);
}
if (pedidos.some((n) => APARTE.includes(n)) && pedidos.length > 1) {
  console.error(
    'Los recorridos «tienda», «facturacion», «anticipos», «taller», «taller-ejemplos», «inventarios», «pcs», «equipo», «movil», «por-pagar» y «manual» se piden solos.',
  );
  process.exit(2);
}
const RECORRER = pedidos.some((n) => APARTE.includes(n))
  ? pedidos
  : pedidos.length
    ? TODOS.filter((n) => pedidos.includes(n))
    : TODOS;
const CAPTURAS = opcion('--capturas') ?? join(tmpdir(), 'recorrido-capturas');
const REUSAR = opcion('--reusar-web');
const MANTENER = args.includes('--mantener');
const REUSAR_ENTORNO = args.includes('--reusar-entorno');
const RECOMPILAR = args.includes('--recompilar-web');
const ENTORNO = opcion('--entorno');
const FASES = opcion('--fases');
const SOLO_REPORTES = opcion('--reportes');
const APAGAR = args.includes('--apagar');
const ENTORNO_JSON = REUSAR ? join(REUSAR, 'entorno.json') : null;
if ((MANTENER || REUSAR_ENTORNO || (APAGAR && !ENTORNO)) && !REUSAR) {
  console.error('--mantener, --reusar-entorno y --apagar piden --reusar-web <carpeta>.');
  process.exit(2);
}
if (ENTORNO && (MANTENER || REUSAR_ENTORNO)) {
  console.error('--entorno no se combina con --mantener ni con --reusar-entorno.');
  process.exit(2);
}
if (APAGAR && !ENTORNO) {
  if (existsSync(ENTORNO_JSON)) apagar(JSON.parse(readFileSync(ENTORNO_JSON, 'utf8')).estado);
  else spawnSync('docker', ['rm', '-f', '-v', NOMBRE]);
  rmSync(ENTORNO_JSON, { force: true });
  process.exit(0);
}
const BACKEND = rutaDe('../../../backend', import.meta.url);
const GUION = rutaDe('navegador', import.meta.url);
const IMAGEN = 'mcr.microsoft.com/playwright:v1.56.0-noble';
const NOMBRE_PW = `recorrido-pw-${process.pid}`;

function ejecutar(cmd, argumentos, opciones = {}) {
  const r = spawnSync(cmd, argumentos, { encoding: 'utf8', ...opciones });
  return r;
}

// El simulador fiscal (candado 1) solo va en Debug: ese recorrido compila siempre, para no probar un binario viejo.
const CONFIGURACION = RECORRER[0] === FIS ? 'Debug' : 'Release';

function compilarServidorSiHaceFalta() {
  const dll = join(
    BACKEND,
    `Anfitrion.Sucursal/bin/${CONFIGURACION}/net10.0/Plataforma.Anfitrion.Sucursal.dll`,
  );
  if (existsSync(dll) && CONFIGURACION === 'Release') return;
  console.log(`Compilando el servidor en ${CONFIGURACION}…`);
  const r = ejecutar(
    'nice',
    ['-n', '10', 'dotnet', 'build', 'Anfitrion.Sucursal', '--configuration', CONFIGURACION],
    { cwd: BACKEND },
  );
  if (r.status !== 0)
    throw new Error('No compiló el servidor:\n' + (r.stdout + r.stderr).slice(-2000));
}

function correrNavegador({ carpetaPw, capturas, minutos = 8 }) {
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
        // La pantalla toma «hoy» del aparato: en UTC, de noche en México, sería mañana para el servidor (422).
        '-e',
        'TZ=America/Mexico_City',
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
      rechazar(new Error(`El navegador pasó de ${minutos} minutos: se abortó.`));
    }, minutos * 60_000);
    h.on('exit', (codigo) => {
      clearTimeout(limite);
      codigo === 0
        ? resolver()
        : rechazar(new Error('El guion del navegador terminó con ' + codigo));
    });
  });
}

/** Los reportes leen sus PDF con `pdftotext` (paquete poppler-utils): sin él cada PDF saldría «sin texto». Se dice antes de empezar. */
function exigirLectorDePdf() {
  if (RECORRER.includes('reportes') && ejecutar('pdftotext', ['-v']).error)
    throw new Error(
      'Falta `pdftotext` (paquete poppler-utils): el recorrido «reportes» lo necesita.',
    );
}

async function main() {
  exigirLectorDePdf();
  let estado = ENTORNO ? await adoptarEntorno(ENTORNO) : null;
  const adoptado = estado !== null;
  if (!estado) {
    estado = estadoNuevo(MANTENER || REUSAR_ENTORNO ? join(REUSAR, 'estado') : undefined);
    if (ENTORNO) {
      rmSync(estado.carpeta, { recursive: true, force: true });
      mkdirSync(ENTORNO, { recursive: true });
      estado.carpeta = ENTORNO;
    }
  }
  let entorno = null;
  let bien = false;
  try {
    let s;
    const preparados = {};
    if (!adoptado) {
      compilarServidorSiHaceFalta();
      // La aplicación: copia compilada con las banderas encendidas (o una ya compilada, para depurar el guion).
      let web, tokenTerminal;
      if (REUSAR && !RECOMPILAR && existsSync(join(REUSAR, 'dist/aplicacion/browser'))) {
        web = join(REUSAR, 'dist/aplicacion/browser');
        tokenTerminal = readFileSync(join(REUSAR, 'token-terminal.txt'), 'utf8').trim();
      } else {
        tokenTerminal =
          REUSAR_ENTORNO && existsSync(join(REUSAR, 'token-terminal.txt'))
            ? readFileSync(join(REUSAR, 'token-terminal.txt'), 'utf8').trim()
            : nuevoTokenDeTerminal();
        const destino = REUSAR ?? join(estado.carpeta, 'web');
        console.log('Compilando la aplicación (copia con banderas encendidas)…');
        web = prepararWeb({
          destino,
          tokenTerminal,
          // `taller` no se toca: el producto la trae encendida (IT-1123).
          ...banderasDelRecorrido(RECORRER),
        });
        if (REUSAR) writeFileSync(join(REUSAR, 'token-terminal.txt'), tokenTerminal);
      }
      if (REUSAR_ENTORNO) {
        entorno = JSON.parse(readFileSync(ENTORNO_JSON, 'utf8'));
        Object.assign(estado, entorno.estado);
        s = entorno.s;
        Object.assign(preparados, entorno.preparados);
        console.log('Reutilizando MySQL y el servidor de la corrida anterior:', estado.api);
      } else {
        console.log('Levantando MySQL y el servidor…');
        const propio =
          RECORRER[0] === FIS
            ? (await import('./facturacion.mjs')).entorno(estado)
            : RECORRER[0] === 'manual'
              ? (await import('./manual.mjs')).entorno()
              : {};
        await levantar({
          web,
          tokenTerminal,
          estado,
          persistente: MANTENER || Boolean(ENTORNO),
          configuracion: CONFIGURACION,
          https: RECORRER[0] === EQU,
          ...propio,
        });
        if (ENTORNO) guardarEntorno(estado, web);
      }
    } else console.log('Reutilizando el entorno de', ENTORNO);
    const c = new ClienteApi(estado.api, estado.tokenTerminal);
    if (!s) {
      if (RECORRER[0] !== SOLO) console.log('Sembrando datos inventados');
      s = [SOLO, 'manual'].includes(RECORRER[0])
        ? {}
        : await sembrar(c, { contrasenaTemporal: estado.contrasenaTemporal });
    }
    const guardar = () => {
      if (MANTENER) {
        const { servidor, ...e } = estado;
        writeFileSync(ENTORNO_JSON, JSON.stringify({ estado: e, s, preparados }), { mode: 0o600 });
      }
    };
    guardar();

    // Lo que necesita el navegador: sin imprimir contraseñas.
    const pw = join(estado.carpeta, 'pw');
    mkdirSync(pw, { recursive: true });
    mkdirSync(CAPTURAS, { recursive: true });
    rmSync(join(pw, 'descargas'), { recursive: true, force: true });
    cpSync(GUION, pw, { recursive: true });
    const tiempos = {};
    let fallos = 0;
    // El token de acceso vive 15 minutos y los recorridos encadenados duran más: sin una sesión nueva, los últimos reciben 401 (IT-316).
    const renovarAdmin = async () => {
      if (s.claveAdmin) s.admin = (await c.iniciarSesion('admin', s.claveAdmin)).token;
    };
    for (const nombre of RECORRER) {
      const modulo = await import(`./${nombre}.mjs`);
      console.log(`\n=== Recorrido: ${nombre} ===`);
      // Un paso fallido no tumba el orquestador: se anota como falla y se sigue con el recorrido siguiente.
      let extra;
      try {
        if (REUSAR_ENTORNO && preparados[nombre]) extra = preparados[nombre];
        else {
          await renovarAdmin();
          extra = (await modulo.preparar(c, s, { carpetaNavegador: pw, estado })) ?? {};
          preparados[nombre] = extra;
          guardar();
        }
      } catch (e) {
        comprueba(`${nombre}: la preparación llegó al final`, false, String(e?.message ?? e));
        continue;
      }
      writeFileSync(
        join(pw, 'siembra.json'),
        JSON.stringify({
          api: estado.api,
          recorrido: nombre,
          fases: FASES ? FASES.split(',') : null,
          soloReportes: SOLO_REPORTES,
          cajero: s.cajero,
          supervisor: s.supervisor,
          ...extra,
        }),
      );
      rmSync(join(pw, `resultado-${nombre}.json`), { force: true });
      let falloDelNavegador = null;
      try {
        await correrNavegador({
          carpetaPw: pw,
          capturas: CAPTURAS,
          // El del rediseño recorre once secciones en escritorio y celular, y el de menús abre «Más opciones» en cada sección
          // de los nueve roles: ninguno cabe ya en 8 minutos.
          minutos:
            nombre === 'reportes'
              ? 25
              : nombre === TAL || nombre === TEJ
                ? 40
                : nombre === INV
                  ? 15
                  : nombre === 'rediseno'
                    ? 45
                    : nombre === 'menus'
                      ? 20
                      : nombre === PPG
                        ? 15
                        : nombre === 'manual'
                          ? 60
                          : 8,
        });
      } catch (e) {
        falloDelNavegador = e;
      }
      const rutaResultado = join(pw, `resultado-${nombre}.json`);
      if (!existsSync(rutaResultado)) {
        fallos++;
        console.error(`El guion de ${nombre} no dejó resultado:`, falloDelNavegador?.message);
        continue;
      }
      const v = JSON.parse(readFileSync(rutaResultado, 'utf8'));
      if (falloDelNavegador)
        comprueba(
          `${nombre}: el guion del navegador llegó al final`,
          false,
          falloDelNavegador.message,
        );
      tiempos[nombre] = v.tiempos;
      try {
        await renovarAdmin();
        await modulo.comprobar({ c, s, v, extra, estado });
      } catch (e) {
        comprueba(
          `${nombre}: las comprobaciones llegaron al final`,
          false,
          String(e?.message ?? e),
        );
      }
    }
    fallos += resumen(tiempos, CAPTURAS);
    if (fallos > 0) process.exitCode = 1;
    bien = true;
  } finally {
    spawnSync('docker', ['rm', '-f', NOMBRE_PW]);
    if (ENTORNO) {
      if (APAGAR) {
        adoptado ? apagarAdoptado(estado) : apagar(estado);
        rmSync(ENTORNO, { recursive: true, force: true });
      } else console.log('Entorno encendido en', ENTORNO, '(--apagar para quitarlo)');
    } else if (REUSAR_ENTORNO || (MANTENER && bien))
      console.log('MySQL y servidor se dejan vivos; apagar con --apagar.');
    else apagar(estado);
  }
}

main().catch((e) => {
  console.error('El recorrido falló:', e.message);
  process.exitCode = 1;
});
