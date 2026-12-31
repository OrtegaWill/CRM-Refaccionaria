// Entorno desechable para el recorrido contra el servidor real (IT-049, punto 6). Datos inventados.
// Levanta un MySQL propio (contenedor con nombre propio, puerto libre, 1 GB), prepara la base con `primera-configuracion`,
// arranca el servidor ya compilado del mismo worktree y sirve la aplicación web desde la ruta que se le indique.
// Siempre lo apaga y lo borra al terminar (`apagar`), pase lo que pase. Sin dependencias nuevas: solo Node y Docker.
//
// Uso (desde src/frontend):  node herramientas/recorrido/entorno-real.mjs --probar
//   --probar            levanta todo, comprueba /core/salud, y lo apaga (verifica el entorno sin recorrer nada)
//   --web <carpeta>     carpeta de la aplicación compilada (Plataforma__Web__Ruta)
// Requisito previo: el servidor compilado en Release (ver el LEEME de herramientas/recorrido).
import { spawn, spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { createServer } from 'node:net';
import {
  closeSync,
  existsSync,
  mkdirSync,
  mkdtempSync,
  openSync,
  readFileSync,
  rmSync,
  writeFileSync,
} from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { rutaDe } from '../rutas.mjs';

const RAIZ = rutaDe('../../../backend', import.meta.url);
// `RECORRIDO_NOMBRE` y `RECORRIDO_CLAVE_ROOT` fijan el contenedor para reutilizarlo entre corridas (`--mantener` de recorrido.mjs).
export const NOMBRE = process.env.RECORRIDO_NOMBRE ?? `recorrido-it049-${process.pid}`;
// Contraseñas del contenedor desechable: ficticias, nacen y mueren con él.
let CLAVE_ROOT = process.env.RECORRIDO_CLAVE_ROOT ?? 'recorrido-' + randomBytes(9).toString('hex');
let nombreActivo = NOMBRE;
// Las dos cuentas de una instalación de verdad (IT-055): el servidor opera con una que solo toca datos y migra con otra.
const CUENTA_OPERAR = 'plataforma_app';
const CUENTA_MIGRAR = 'plataforma_mig';
// Nombre de la organización con que nace la instalación. El recorrido `manual` (IT-1150, DEC-345) pide uno neutro con
// `levantar({ organizacion })`, porque sale en Administración > Empresa; los demás recorridos se quedan con este.
export const ORGANIZACION_DE_PRUEBA = 'Organizacion de prueba';
export const nuevoTokenDeTerminal = () => 'terminal-recorrido-' + randomBytes(16).toString('hex');

const esperar = (ms) => new Promise((r) => setTimeout(r, ms));

function puertoLibre() {
  return new Promise((resolver, rechazar) => {
    const s = createServer();
    s.once('error', rechazar);
    s.listen(0, '127.0.0.1', () => {
      const { port } = s.address();
      s.close(() => resolver(port));
    });
  });
}

function docker(...args) {
  return spawnSync('docker', args, { encoding: 'utf8' });
}

/** Un estado vacío: quien llama lo pasa a `levantar` y siempre puede apagarlo, aunque `levantar` falle a medias. */
export const estadoNuevo = (carpeta) => {
  if (carpeta) mkdirSync(carpeta, { recursive: true });
  return {
    nombre: NOMBRE,
    servidor: null,
    carpeta: carpeta ?? mkdtempSync(join(tmpdir(), 'recorrido-')),
  };
};

/** Guarda lo necesario para volver a conectarse a un entorno que se dejó encendido (`--entorno`). Solo datos inventados de un contenedor desechable. */
export function guardarEntorno(estado, web) {
  writeFileSync(
    join(estado.carpeta, 'entorno.json'),
    JSON.stringify({
      nombre: nombreActivo,
      claveRoot: CLAVE_ROOT,
      api: estado.api,
      tokenTerminal: estado.tokenTerminal,
      sucursalId: estado.sucursalId,
      contrasenaTemporal: estado.contrasenaTemporal,
      servidorPid: estado.servidor?.pid ?? estado.servidorPid,
      web,
    }),
  );
}

/** Reconecta con un entorno dejado encendido: devuelve su estado o `null` si ya no responde. */
export async function adoptarEntorno(carpeta) {
  const ruta = join(carpeta, 'entorno.json');
  if (!existsSync(ruta)) return null;
  const e = JSON.parse(readFileSync(ruta, 'utf8'));
  try {
    const s = await fetch(`${e.api}/core/salud`);
    if (!s.ok) return null;
  } catch {
    return null;
  }
  nombreActivo = e.nombre;
  CLAVE_ROOT = e.claveRoot;
  return { ...e, carpeta, servidor: null, servidorPid: e.servidorPid };
}

/** Apaga un entorno dejado encendido: el servidor por su identificador exacto y el contenedor por su nombre. */
export function apagarAdoptado(e) {
  if (e?.servidorPid) {
    try {
      process.kill(e.servidorPid, 'SIGTERM');
    } catch {
      /* ya no estaba */
    }
  }
  docker('rm', '-f', '-v', nombreActivo);
}

/**
 * IT-1075: certificado de servidor inventado (autofirmado, para 127.0.0.1) en un PFX con contraseña desechable, en su propia carpeta (el
 * servidor vigila la carpeta del PFX). Devuelve las variables del servidor: los dos puntos y el certificado. Necesita `openssl`.
 */
function certificadoDeServidor(carpeta, puertoApi, puertoHttps) {
  const dir = join(carpeta, 'https');
  mkdirSync(dir, { recursive: true });
  const contrasena = 'pfx-' + randomBytes(9).toString('hex');
  const openssl = (...a) => {
    const r = spawnSync('openssl', a, {
      encoding: 'utf8',
      env: { ...process.env, FRASE: contrasena },
    });
    if (r.status !== 0)
      throw new Error('openssl falló: ' + String(r.stderr || r.error).slice(-500));
  };
  openssl(
    'req',
    '-x509',
    '-newkey',
    'ec',
    '-pkeyopt',
    'ec_paramgen_curve:prime256v1',
    '-nodes',
    '-days',
    '400',
    '-subj',
    '/CN=Servidor inventado del recorrido',
    '-addext',
    'subjectAltName=IP:127.0.0.1',
    '-keyout',
    join(dir, 'servidor.key'),
    '-out',
    join(dir, 'servidor.crt'),
  );
  const pfx = join(dir, 'servidor.pfx');
  openssl(
    'pkcs12',
    '-export',
    '-inkey',
    join(dir, 'servidor.key'),
    '-in',
    join(dir, 'servidor.crt'),
    '-passout',
    'env:FRASE',
    '-out',
    pfx,
  );
  return {
    ASPNETCORE_URLS: `http://127.0.0.1:${puertoApi};https://127.0.0.1:${puertoHttps}`,
    Plataforma__Https__Certificado: pfx,
    Plataforma__Https__Contrasena: contrasena,
  };
}

/** Los argumentos de `primera-configuracion`; solo `organizacion` cambia entre recorridos. */
export const argumentosPrimeraConfiguracion = ({ organizacion = ORGANIZACION_DE_PRUEBA } = {}) => [
  'primera-configuracion',
  '--organizacion',
  organizacion,
  '--empresa',
  'Empresa de prueba SA',
  '--rfc',
  'XAXX010101000',
  '--sucursal-codigo',
  'S1',
  '--sucursal-nombre',
  'Sucursal de prueba',
  '--zona',
  'America/Mexico_City',
  '--admin-nombre-acceso',
  'admin',
  '--admin-nombre',
  'Administrador de prueba',
];

export async function levantar({
  web,
  tokenTerminal = nuevoTokenDeTerminal(),
  estado = estadoNuevo(),
  persistente = false,
  // IT-098: el simulador fiscal solo existe en la compilación Debug; `ajustes` son variables propias de un recorrido.
  configuracion = 'Release',
  ajustes = {},
  // IT-1075: además del punto HTTP de siempre, uno HTTPS con un certificado de servidor inventado, para que un navegador presente su
  // certificado de cliente (la huella del equipo solo sale de la conexión TLS). Apagado por omisión: los demás recorridos no cambian.
  https = false,
  organizacion = ORGANIZACION_DE_PRUEBA,
} = {}) {
  const puertoMysql = await puertoLibre();
  const puertoApi = await puertoLibre();
  let puertoHttps = null;
  while (https && (puertoHttps === null || puertoHttps === puertoApi))
    puertoHttps = await puertoLibre();
  const r = docker(
    'run',
    '-d',
    '--name',
    NOMBRE,
    '--memory',
    '1g',
    '-p',
    `127.0.0.1:${puertoMysql}:3306`,
    '-e',
    `MYSQL_ROOT_PASSWORD=${CLAVE_ROOT}`,
    '-e',
    'MYSQL_DATABASE=recorrido',
    'mysql:8.4',
  );
  if (r.status !== 0) throw new Error('No se pudo levantar MySQL: ' + r.stderr);
  for (let i = 0; i < 90; i++) {
    const s = docker(
      'exec',
      nombreActivo,
      'mysqladmin',
      '-uroot',
      `-p${CLAVE_ROOT}`,
      'ping',
      '--silent',
    );
    if (s.status === 0 && i > 3) break;
    await esperar(2000);
    if (i === 89) throw new Error('MySQL no respondió a tiempo');
  }
  // `ping` responde también al servidor temporal de la inicialización de la imagen: se espera a que la clave de root ya sirva.
  for (let i = 0; i < 60; i++) {
    if (docker('exec', NOMBRE, 'mysql', '-uroot', `-p${CLAVE_ROOT}`, '-e', 'SELECT 1').status === 0)
      break;
    await esperar(2000);
    if (i === 59) throw new Error('MySQL no aceptó la clave de root a tiempo');
  }
  // Como el instalador: la cuenta de migrar es dueña de la base; la de operar no recibe nada, el comando «migrar» le concede tabla por tabla.
  const claveOperar = 'op-' + randomBytes(9).toString('hex');
  const claveMigrar = 'mg-' + randomBytes(9).toString('hex');
  const cuentas = docker(
    'exec',
    NOMBRE,
    'mysql',
    '-uroot',
    `-p${CLAVE_ROOT}`,
    '-e',
    `CREATE USER '${CUENTA_OPERAR}'@'%' IDENTIFIED BY '${claveOperar}'; CREATE USER '${CUENTA_MIGRAR}'@'%' IDENTIFIED BY '${claveMigrar}'; GRANT ALL PRIVILEGES ON \`recorrido\`.* TO '${CUENTA_MIGRAR}'@'%' WITH GRANT OPTION;`,
  );
  if (cuentas.status !== 0)
    throw new Error('No se crearon las dos cuentas: ' + cuentas.stderr.replace(CLAVE_ROOT, '***'));
  const cadena = (u, c) =>
    `Server=127.0.0.1;Port=${puertoMysql};Database=recorrido;User ID=${u};Password=${c}`;
  const dll = join(
    RAIZ,
    `Anfitrion.Sucursal/bin/${configuracion}/net10.0/Plataforma.Anfitrion.Sucursal.dll`,
  );
  if (!existsSync(dll)) throw new Error(`Falta compilar el servidor en ${configuracion}: ${dll}`);
  const env = {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Development',
    ASPNETCORE_URLS: `http://127.0.0.1:${puertoApi}`,
    ...(https ? certificadoDeServidor(estado.carpeta, puertoApi, puertoHttps) : {}),
    Plataforma__BaseDatos__CadenaConexion: cadena(CUENTA_OPERAR, claveOperar),
    Plataforma__Migraciones__Ruta: join(RAIZ, '../../database/migrations'),
    ...(web ? { Plataforma__Web__Ruta: web } : {}),
    ...ajustes,
  };
  // Solo los comandos llevan la cuenta de migrar; el servicio no (como `comando.sh` del instalador).
  const envComandos = {
    ...env,
    Plataforma__BaseDatos__CadenaConexionMigrar: cadena(CUENTA_MIGRAR, claveMigrar),
  };
  const dotnet = (...a) => spawnSync('dotnet', [dll, ...a], { env: envComandos, encoding: 'utf8' });
  const c = dotnet(...argumentosPrimeraConfiguracion({ organizacion }));
  if (c.status !== 0) throw new Error('primera-configuracion falló: ' + c.stdout + c.stderr);
  // La terminal de desarrollo necesita la sucursal, que `primera-configuracion` acaba de crear: se lee y se agrega.
  const q = docker(
    'exec',
    NOMBRE,
    'mysql',
    '-uroot',
    `-p${CLAVE_ROOT}`,
    '-N',
    '-B',
    'recorrido',
    '-e',
    'SELECT LOWER(BIN_TO_UUID(id)) FROM core_sucursal LIMIT 1',
  );
  const sucursalId = q.stdout.trim().split('\n').pop();
  if (!/^[0-9a-f-]{36}$/.test(sucursalId))
    throw new Error('No se encontró la sucursal: ' + q.stdout + q.stderr);
  env.Plataforma__Dispositivo__Desarrollo__Token = tokenTerminal;
  env.Plataforma__Dispositivo__Desarrollo__SucursalId = sucursalId;
  env.Plataforma__Dispositivo__Desarrollo__DispositivoId = '00000000-0000-7000-8000-0000000000d1';
  estado.sucursalId = sucursalId;
  estado.contrasenaTemporal = /Contraseña temporal:\s*(\S+)/.exec(c.stdout)?.[1] ?? null; // se muestra una sola vez: solo en memoria
  // El instalador arranca el servicio con `EjecutarAlArrancar=false`: la estructura ya la migró el comando.
  env.Plataforma__Migraciones__EjecutarAlArrancar = 'false';
  if (persistente) {
    const registro = openSync(join(estado.carpeta, 'servidor.log'), 'a');
    estado.servidor = spawn('dotnet', [dll], {
      env,
      stdio: ['ignore', registro, registro],
      detached: true,
    });
    estado.servidor.unref();
    closeSync(registro);
  } else estado.servidor = spawn('dotnet', [dll], { env, stdio: 'ignore' });
  estado.servidorPid = estado.servidor.pid;
  estado.api = `http://127.0.0.1:${puertoApi}/api/v1`;
  if (https) estado.https = `https://127.0.0.1:${puertoHttps}`;
  estado.tokenTerminal = tokenTerminal;
  for (let i = 0; i < 60; i++) {
    try {
      const s = await fetch(`${estado.api}/core/salud`);
      if (s.ok && (await s.json()).estado === 'ok') return estado;
    } catch {
      /* todavía no escucha */
    }
    await esperar(1000);
  }
  throw new Error('El servidor no quedó sano');
}

/** Una consulta SQL de solo lectura a la base del recorrido (para comprobar lo que quedó guardado). Devuelve las filas como texto. */
export function sql(consulta) {
  const r = docker(
    'exec',
    nombreActivo,
    'mysql',
    '-uroot',
    `-p${CLAVE_ROOT}`,
    '-N',
    '-B',
    'recorrido',
    '-e',
    consulta,
  );
  if (r.status !== 0) throw new Error('SQL falló: ' + r.stderr.replace(CLAVE_ROOT, '***'));
  return r.stdout
    .trim()
    .split('\n')
    .filter(Boolean)
    .map((l) => l.split('\t'));
}

/** Apaga lo que levantó este proceso y nada más. */
export function apagar(estado) {
  estado?.servidor?.kill('SIGTERM');
  if (estado?.servidorPid && !estado.servidor) {
    try {
      process.kill(estado.servidorPid, 'SIGTERM'); // un servidor que quedó vivo entre corridas (`--mantener`): solo el que se levantó aquí
    } catch {
      /* ya no estaba */
    }
  }
  docker('rm', '-f', '-v', nombreActivo);
  if (estado?.carpeta) rmSync(estado.carpeta, { recursive: true, force: true });
}

if (process.argv[1]?.endsWith('entorno-real.mjs') && process.argv.includes('--probar')) {
  let estado;
  try {
    estado = await levantar({});
    console.log(
      'Entorno sano:',
      estado.api,
      '| contraseña temporal leída:',
      estado.contrasenaTemporal !== null,
    );
  } finally {
    apagar(estado);
  }
}
