import { ESLint } from 'eslint';
import { rutaDe } from './rutas.mjs';
import { describe, expect, it } from 'vitest';

/**
 * IT-002, criterio 3: la biblioteca ui no puede importar de nucleo, de la aplicación ni de módulos
 * de negocio. Se corre el mismo eslint.config.mjs que el lint real sobre código de ejemplo que
 * se finge dentro de bibliotecas/ui/.
 */
const eslint = new ESLint({ cwd: rutaDe('..', import.meta.url) });

async function violaciones(codigo, archivo) {
  const [resultado] = await eslint.lintText(codigo, { filePath: archivo });
  return resultado.messages.filter((m) => m.ruleId === 'no-restricted-imports');
}

const EN_UI = 'bibliotecas/ui/boton/boton.ts';

describe('Frontera de la biblioteca ui (IT-002, criterio 3)', () => {
  const prohibidos = [
    ["import { TemaServicio } from '@nucleo';", 'alias de nucleo'],
    ["import { x } from '@nucleo/tema/tema.servicio';", 'subruta por alias de nucleo'],
    ["import { x } from '../../nucleo/tema/tema.servicio';", 'ruta relativa a nucleo'],
    ["import { x } from '../../../aplicacion/src/app/app';", 'ruta relativa a la aplicación'],
    ["import { x } from '@terceros';", 'biblioteca de un módulo de negocio (alias)'],
    ["import { x } from '../../pos/venta';", 'sin alias: carpeta de módulo'],
    ["import { x } from '../../bibliotecas/inventarios/saldo';", 'ruta a biblioteca de negocio'],
  ];
  for (const [codigo, descripcion] of prohibidos) {
    it(`falla: ui importando ${descripcion}`, async () => {
      const v = await violaciones(`${codigo}\nexport const a = 1;\n`, EN_UI);
      expect(v.length).toBeGreaterThan(0);
    });
  }

  it('permite imports dentro de ui y de las librerías de interfaz', async () => {
    const codigo = [
      "import { Component } from '@angular/core';",
      "import { LucideAngularModule } from '@lucide/angular';",
      "import { Boton } from '../boton/boton';",
      "import { Insignia } from '@ui/insignia/insignia';",
      "import { Dialog } from '@angular/cdk/dialog';",
      "import { CdkVirtualScrollViewport } from '@angular/cdk/scrolling';",
      "import { Tabla } from '../tabla/tabla';",
    ].join('\n');
    expect(await violaciones(`${codigo}\nexport const a = 1;\n`, EN_UI)).toHaveLength(0);
  });

  it('la regla no aplica fuera de ui: nucleo sí puede importar de ui y la aplicación de nucleo', async () => {
    expect(
      await violaciones(
        "import { x } from '@nucleo';\nexport const a = 1;\n",
        'aplicacion/src/app/app.ts',
      ),
    ).toHaveLength(0);
  });
});
