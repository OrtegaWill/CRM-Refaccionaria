// RECORRIDOS COMPLETOS CONTRA EL SERVIDOR REAL (IT-049, IT-052). Un solo comando, desde src/frontend:
//
//   Vueltas baratas del recorrido «tienda» (IT-062): `--entorno <carpeta>` deja encendido el entorno (MySQL, servidor y aplicación) y lo
//   reutiliza en la siguiente corrida; `--fases B,C` corre solo esas fases del guion (las anteriores ya quedaron hechas en ese entorno);
//   `--apagar` lo apaga al terminar. Sin `--entorno` todo nace y muere en la corrida, como siempre.
//
//   node herramientas/recorrido/recorrido.mjs [venta] [compras] [cotizaciones] [automotriz] [devoluciones] [menus] | tienda (sola) [--capturas <carpeta>] [--reusar-web <carpeta>]
//
// Sin nombres recorre todos, en ese orden. Levanta desde cero MySQL (contenedor propio), el servidor ya compilado y una COPIA de la
// aplicación con las banderas encendidas (`entorno.ts` del repositorio no se toca); siembra datos inventados una sola vez; opera
// la pantalla con un navegador real en un contenedor de Playwright; y comprueba al centavo contra su propio cálculo, la API y la
// base. Cada recorrido son dos archivos con el mismo nombre: `navegador/<nombre>.mjs` (el guion) y `<nombre>.mjs` (`preparar` y
// `comprobar`). Apaga todo siempre, aunque falle. NO corre en la integración continua ni en `npm run verificar`: necesita Docker,
// el SDK de .NET y red para bajar Playwright. Requisitos: Node 26, Docker, `dotnet` (con /opt/dotnet antepuesto al PATH si hace
// falta; define DOTNET_ROOT).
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

const TODOS = ['venta', 'compras', 'cotizaciones', 'automotriz', 'devoluciones', 'menus'];
const args = process.argv.slice(2);
const opcion = (n) => (args.includes(n) ? args[args.indexOf(n) + 1] : null);
const opcionesConValor = ['--capturas', '--reusar-web', '--entorno', '--fases'];
const pedidos = args.filter(
  (a, i) => !a.startsWith('--') && !opcionesConValor.includes(args[i - 1]),
);
// `tienda` (IT-062) parte de una instalación vacía: se pide solo, sin la siembra por API de los demás.
const SOLO = 'tienda';
const desconocidos = pedidos.filter((n) => !TODOS.includes(n) && n !== SOLO);
if (desconocidos.length) {
  console.error(
    'Recorrido desconocido:',
    desconocidos.join(', '),
    '| los hay:',
    [...TODOS, SOLO].join(', '),
  );
  process.exit(2);
}
if (pedidos.includes(SOLO) && pedidos.length > 1) {
  console.error('El recorrido «tienda» parte de una instalación vacía: se pide solo.');
  process.exit(2);
}
const RECORRER = pedidos.includes(SOLO)
  ? [SOLO]
  : pedidos.length
    ? TODOS.filter((n) => pedidos.includes(n))
    : TODOS;
const CAPTURAS = opcion('--capturas') ?? join(tmpdir(), 'recorrido-capturas');
const REUSAR = opcion('--reusar-web');
const ENTORNO = opcion('--entorno');
const FASES = opcion('--fases');
const APAGAR = args.includes('--apagar');
const BACKEND = rutaDe('../../../backend', import.meta.url);
const GUION = rutaDe('navegador', import.meta.url);
const IMAGEN = 'mcr.microsoft.com/playwright:v1.56.0-noble';
const NOMBRE_PW = `recorrido-pw-${process.pid}`;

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

async function main() {
  let estado = ENTORNO ? await adoptarEntorno(ENTORNO) : null;
  const adoptado = estado !== null;
  if (!estado) {
    estado = estadoNuevo();
    if (ENTORNO) {
      rmSync(estado.carpeta, { recursive: true, force: true });
      mkdirSync(ENTORNO, { recursive: true });
      estado.carpeta = ENTORNO;
    }
  }
  try {
    let tokenTerminal;
    if (!adoptado) {
      compilarServidorSiHaceFalta();
      // La aplicación: copia compilada con las banderas encendidas (o una ya compilada, para depurar el guion).
      let web;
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
      await levantar({
        web,
        tokenTerminal,
        estado,
        dosCuentas: RECORRER[0] === SOLO,
        persistente: Boolean(ENTORNO),
      });
      if (ENTORNO) guardarEntorno(estado, web);
    } else console.log('Reutilizando el entorno de', ENTORNO);
    const c = new ClienteApi(estado.api, estado.tokenTerminal);
    if (RECORRER[0] !== SOLO) console.log('Sembrando datos inventados');
    const s =
      RECORRER[0] === SOLO
        ? {}
        : await sembrar(c, { contrasenaTemporal: estado.contrasenaTemporal });

    // Lo que necesita el navegador: sin imprimir contraseñas.
    const pw = join(estado.carpeta, 'pw');
    mkdirSync(pw, { recursive: true });
    mkdirSync(CAPTURAS, { recursive: true });
    cpSync(GUION, pw, { recursive: true });
    const tiempos = {};
    let fallos = 0;
    for (const nombre of RECORRER) {
      const modulo = await import(`./${nombre}.mjs`);
      console.log(`\n=== Recorrido: ${nombre} ===`);
      // Un paso fallido no tumba el orquestador: se anota como falla y se sigue con el recorrido siguiente.
      let extra;
      try {
        extra = (await modulo.preparar(c, s, { carpetaNavegador: pw, estado })) ?? {};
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
          cajero: s.cajero,
          supervisor: s.supervisor,
          ...extra,
        }),
      );
      rmSync(join(pw, `resultado-${nombre}.json`), { force: true });
      let falloDelNavegador = null;
      try {
        await correrNavegador({ carpetaPw: pw, capturas: CAPTURAS });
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
  } finally {
    spawnSync('docker', ['rm', '-f', NOMBRE_PW]);
    if (!ENTORNO) apagar(estado);
    else if (APAGAR) {
      adoptado ? apagarAdoptado(estado) : apagar(estado);
      rmSync(ENTORNO, { recursive: true, force: true });
    } else console.log('Entorno encendido en', ENTORNO, '(--apagar para quitarlo)');
  }
}

main().catch((e) => {
  console.error('El recorrido falló:', e.message);
  process.exitCode = 1;
});
