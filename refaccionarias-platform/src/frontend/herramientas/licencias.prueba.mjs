import { execFileSync, spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { analizar, esAceptable } from './licencias.mjs';
import { rutaDe } from './rutas.mjs';

const lockReal = JSON.parse(readFileSync(new URL('../package-lock.json', import.meta.url), 'utf8'));
const guion = rutaDe('./licencias.mjs', import.meta.url);

const lockCon = (extra) => ({ packages: { '': {}, ...extra } });

describe('Prueba de licencias de npm (IT-002, criterio 10)', () => {
  it('el package-lock.json real no tiene paquetes con licencia prohibida ni sin declarar', () => {
    expect(analizar(lockReal)).toEqual([]);
  });

  it('el guion termina con código 0 sobre el lock real', () => {
    expect(() => execFileSync('node', [guion], { stdio: 'pipe' })).not.toThrow();
  });

  for (const licencia of [
    'GPL-3.0',
    'GPL-2.0-only',
    'AGPL-3.0-or-later',
    'LGPL-2.1',
    'LGPL-3.0-only',
    '(MIT AND GPL-3.0)',
  ]) {
    it(`falla con un paquete simulado ${licencia}`, () => {
      const fallas = analizar(
        lockCon({ 'node_modules/paquete-malo': { version: '1.0.0', license: licencia } }),
      );
      expect(fallas).toHaveLength(1);
      expect(fallas[0].paquete).toBe('paquete-malo@1.0.0');
    });
  }

  it('falla con un paquete sin licencia declarada o UNLICENSED', () => {
    expect(analizar(lockCon({ 'node_modules/a': { version: '1.0.0' } }))).toHaveLength(1);
    expect(
      analizar(lockCon({ 'node_modules/b': { version: '1.0.0', license: 'UNLICENSED' } })),
    ).toHaveLength(1);
  });

  it('falla también con paquetes de desarrollo', () => {
    expect(
      analizar(lockCon({ 'node_modules/c': { version: '1.0.0', license: 'GPL-3.0', dev: true } })),
    ).toHaveLength(1);
  });

  it('acepta las licencias permitidas y una doble licencia con alternativa permitida', () => {
    for (const l of [
      'MIT',
      'ISC',
      'Apache-2.0',
      'BSD-3-Clause',
      'OFL-1.1',
      'MPL-2.0',
      '(MIT OR GPL-3.0-or-later)',
    ]) {
      expect(esAceptable(l), l).toBe(true);
    }
  });

  it('el guion termina con código distinto de 0 con un lock que tiene un paquete GPL simulado', () => {
    const dir = mkdtempSync(join(tmpdir(), 'licencias-'));
    const ruta = join(dir, 'package-lock.json');
    writeFileSync(
      ruta,
      JSON.stringify(lockCon({ 'node_modules/malo': { version: '2.0.0', license: 'GPL-3.0' } })),
    );
    const r = spawnSync('node', [guion, ruta], { encoding: 'utf8' });
    expect(r.status).toBe(1);
    expect(r.stderr).toContain('malo@2.0.0');
  });
});
