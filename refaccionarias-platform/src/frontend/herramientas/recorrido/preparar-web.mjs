// Compila la aplicación para el recorrido (IT-049, punto 6) en una COPIA temporal: `entorno.ts` del repositorio no se toca.
// Las banderas son las del producto (IT-052). En la copia se pone un token de terminal ficticio y aleatorio (el servidor del recorrido
// lo admite como terminal de desarrollo); `pcConParDeClaves` se apaga porque el recorrido no enrola una PC con claves, salvo en
// el de PCs (IT-1072), cuyo navegador se activa como PC.
import { spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, readFileSync, symlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { rutaDe } from '../rutas.mjs';

const RAIZ = rutaDe('../..', import.meta.url);

/** Devuelve la carpeta `browser` de la aplicación compilada dentro de `destino`. */
export function prepararWeb({
  destino,
  tokenTerminal,
  fis = false,
  anticipos = false,
  taller = false,
  pcConParDeClaves = false,
}) {
  mkdirSync(destino, { recursive: true });
  for (const f of ['angular.json', 'tsconfig.json', 'package.json'])
    cpSync(join(RAIZ, f), join(destino, f));
  for (const d of ['aplicacion', 'bibliotecas'])
    cpSync(join(RAIZ, d), join(destino, d), { recursive: true });
  if (!existsSync(join(destino, 'node_modules')))
    symlinkSync(join(RAIZ, 'node_modules'), join(destino, 'node_modules'), 'dir');
  const archivo = join(destino, 'aplicacion/src/app/entorno.ts');
  let t = readFileSync(archivo, 'utf8');
  const cambios = [
    [/tokenTerminal: null/, `tokenTerminal: '${tokenTerminal}'`],
    [/pcConParDeClaves: true/, `pcConParDeClaves: ${pcConParDeClaves}`],
    // IT-054: AUT se enciende SOLO en la copia del recorrido; el entorno del repositorio no se toca hasta que el coordinador decida.
    [/\baut:\s*(false|true)\b/, 'aut: true'],
    // IT-054, parte 2: lo mismo con `devoluciones` (cancelar, devolver y reembolsar).
    [/\bdevoluciones:\s*(false|true)\b/, 'devoluciones: true'],
    // IT-057: `rep` se enciende en la copia del recorrido de reportes.
    [/\brep:\s*(false|true)\b/, 'rep: true'],
    // IT-098: `fis` se enciende solo en la copia del recorrido de facturación.
    ...(fis ? [[/\bfis:\s*(false|true)\b/, 'fis: true']] : []),
    // IT-104: `anticipos` se enciende en la copia de su recorrido, como en desarrollo.
    ...(anticipos ? [[/\banticipos:\s*(false|true)\b/, 'anticipos: true']] : []),
    // IT-771: `taller` se enciende solo en la copia del recorrido de taller.
    ...(taller ? [[/\btaller:\s*(false|true)\b/, 'taller: true']] : []),
  ];
  for (const [de, a] of cambios) {
    if (!de.test(t)) throw new Error('El entorno cambió y el recorrido no encuentra: ' + de);
    t = t.replace(de, a);
  }
  // Las banderas son las del producto (IT-052): el guion solo avisa si alguna que necesita está apagada.
  for (const b of ['venPos', 'fin', 'com', 'cotizaciones', 'crm'])
    if (!new RegExp(`\\b${b}:\\s*true\\b`).test(t))
      throw new Error(`La bandera «${b}» está apagada en entorno.ts y el recorrido la necesita.`);
  writeFileSync(archivo, t);
  const r = spawnSync(
    process.execPath,
    [join(destino, 'node_modules/@angular/cli/bin/ng.js'), 'build', 'aplicacion'],
    { cwd: destino, encoding: 'utf8' },
  );
  if (r.status !== 0)
    throw new Error(
      'La compilación de la copia falló:\n' + r.stdout.slice(-2000) + r.stderr.slice(-2000),
    );
  return join(destino, 'dist/aplicacion/browser');
}
