// Compila la aplicación para el recorrido (IT-049, punto 6) en una COPIA temporal: `entorno.ts` del repositorio no se toca.
// En la copia se encienden `venPos`, `fin`, `com` y `cotizaciones` y se pone un token de terminal ficticio y aleatorio (el servidor del recorrido
// lo admite como terminal de desarrollo); `pcConParDeClaves` se apaga porque el recorrido no enrola una PC con claves.
import { spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, readFileSync, symlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { rutaDe } from '../rutas.mjs';

const RAIZ = rutaDe('../..', import.meta.url);

/** Devuelve la carpeta `browser` de la aplicación compilada dentro de `destino`. */
export function prepararWeb({ destino, tokenTerminal }) {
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
    [/pcConParDeClaves: true/, 'pcConParDeClaves: false'],
    [/venPos: false/, 'venPos: true'],
    [/fin: false/, 'fin: true'],
    [/com: false/, 'com: true'],
    [/cotizaciones: false/, 'cotizaciones: true'],
  ];
  for (const [de, a] of cambios) {
    if (!de.test(t)) throw new Error('El entorno cambió y el recorrido no encuentra: ' + de);
    t = t.replace(de, a);
  }
  writeFileSync(archivo, t);
  const r = spawnSync(
    process.execPath,
    [join(destino, 'node_modules/@angular/cli/bin/ng.js'), 'build'],
    { cwd: destino, encoding: 'utf8' },
  );
  if (r.status !== 0)
    throw new Error(
      'La compilación de la copia falló:\n' + r.stdout.slice(-2000) + r.stderr.slice(-2000),
    );
  return join(destino, 'dist/aplicacion/browser');
}
