import { ESLint } from 'eslint';
import { rutaDe } from './rutas.mjs';
import { describe, expect, it } from 'vitest';

/**
 * SPEC-SYN-003 §6, IT-641 (lint de la frontera portal y sucursal, también por rutas relativas).
 * Se corre el mismo eslint.config.mjs que el lint real sobre código de ejemplo que se finge
 * dentro de portal/ y de bibliotecas/portal/ (y de aplicacion/ para la frontera inversa).
 */
const eslint = new ESLint({ cwd: rutaDe('..', import.meta.url) });

async function violaciones(codigo, archivo) {
  const [resultado] = await eslint.lintText(codigo, { filePath: archivo });
  return resultado.messages.filter((m) => m.ruleId === 'no-restricted-imports');
}

/** Código de ejemplo con un import; el export evita el aviso de módulo vacío. */
const con = (importacion) => `${importacion}\nexport const a = 1;\n`;

const EN_PORTAL = 'portal/src/app/app.ts';
const EN_PORTAL_BIBLIOTECA = 'bibliotecas/portal/pantallas/inicio.ts';
const EN_APLICACION = 'aplicacion/src/app/app.ts';

describe('Frontera portal y sucursal (SPEC-SYN-003 §6, IT-641)', () => {
  describe('el portal no importa sesión, autorización, dispositivo ni actualización', () => {
    const prohibidos = [
      ["import { x } from '@nucleo/sesion/sesion.servicio';", 'alias de sesión'],
      [
        "import { x } from '../../bibliotecas/nucleo/sesion/sesion.servicio';",
        'ruta relativa a sesión',
      ],
      [
        "import { x } from '../../bibliotecas/nucleo/autorizacion/autorizacion';",
        'ruta relativa a autorización',
      ],
      [
        "import { x } from '../../bibliotecas/nucleo/dispositivo/pc';",
        'ruta relativa a dispositivo',
      ],
      [
        "import { x } from '../../bibliotecas/nucleo/actualizacion/version';",
        'ruta relativa a actualización',
      ],
      ["import { x } from '../../../aplicacion/src/app/app';", 'ruta relativa a la aplicación'],
    ];
    for (const [codigo, descripcion] of prohibidos) {
      it(`falla en portal/: ${descripcion}`, async () => {
        expect(await violaciones(con(codigo), EN_PORTAL)).not.toHaveLength(0);
      });
      it(`falla en bibliotecas/portal/: ${descripcion}`, async () => {
        expect(await violaciones(con(codigo), EN_PORTAL_BIBLIOTECA)).not.toHaveLength(0);
      });
    }
  });

  describe('el portal no importa el barril de nucleo, ni por alias ni por ruta relativa', () => {
    const barriles = [
      ["import { x } from '@nucleo';", 'barril por alias'],
      ["import { x } from '../../bibliotecas/nucleo';", 'barril por ruta relativa'],
      ["import { x } from '../../bibliotecas/nucleo/index';", 'barril por ruta relativa con index'],
    ];
    for (const [codigo, descripcion] of barriles) {
      it(`falla en portal/: ${descripcion}`, async () => {
        expect(await violaciones(con(codigo), EN_PORTAL)).not.toHaveLength(0);
      });
      it(`falla en bibliotecas/portal/: ${descripcion}`, async () => {
        expect(await violaciones(con(codigo), EN_PORTAL_BIBLIOTECA)).not.toHaveLength(0);
      });
    }
  });

  describe('lo permitido pasa', () => {
    const permitidos = [
      ["import { x } from '@nucleo/formato';", 'formato por alias'],
      ["import { x } from '@nucleo/formato/formato';", 'subruta de formato por alias'],
      [
        "import { x } from '../../bibliotecas/nucleo/formato/formato';",
        'formato por ruta relativa',
      ],
      ["import { Component } from '@angular/core';", 'Angular'],
    ];
    for (const [codigo, descripcion] of permitidos) {
      it(`permite en portal/: ${descripcion}`, async () => {
        expect(await violaciones(con(codigo), EN_PORTAL)).toHaveLength(0);
      });
      it(`permite en bibliotecas/portal/: ${descripcion}`, async () => {
        expect(await violaciones(con(codigo), EN_PORTAL_BIBLIOTECA)).toHaveLength(0);
      });
    }
  });

  describe('la sucursal no llega al portal, ni por alias ni por ruta relativa', () => {
    const prohibidos = [
      ["import { x } from '@portal';", 'alias del portal'],
      [
        "import { x } from '../../bibliotecas/portal/portal.servicio';",
        'ruta relativa a bibliotecas/portal',
      ],
      ["import { x } from '../../../portal/src/main';", 'ruta relativa a portal/src'],
    ];
    for (const [codigo, descripcion] of prohibidos) {
      it(`falla en aplicacion/: ${descripcion}`, async () => {
        expect(await violaciones(con(codigo), EN_APLICACION)).not.toHaveLength(0);
      });
    }

    it('permite en aplicacion/ las bibliotecas de nucleo por ruta relativa', async () => {
      expect(
        await violaciones(
          con("import { x } from '../../../bibliotecas/nucleo/sesion/sesion.servicio';"),
          EN_APLICACION,
        ),
      ).toHaveLength(0);
    });
  });
});
