import type { LucideIconData } from '@lucide/angular';

/*
 * Iconos de `ui-aviso` como datos (IT-878, DEC-317). Cada componente de icono de Lucide trae su propia plantilla compilada
 * y entra al paquete inicial; `LucideDynamicIcon` acepta el mismo icono como objeto de datos y dibuja el mismo SVG, con las
 * mismas clases (`lucide lucide-<nombre>` y las de sus alias).
 *
 * Origen: Lucide (https://lucide.dev), `@lucide/angular` 1.84.0, licencia ISC; `name`, `size`, `node` y `aliases` copiados
 * tal cual de `LucideCircleCheck`, `LucideTriangleExclamationPoint`, `LucideOctagonExclamationPoint` y `LucideInfo`.
 */

export const ICONO_CORRECTO: LucideIconData = {
  name: 'circle-check',
  size: 24,
  node: [
    ['circle', { cx: '12', cy: '12', r: '10', key: '1mglay' }],
    ['path', { d: 'm16 9-5.5 5.5L8 12', key: 'xofnsj' }],
  ],
  aliases: ['check-circle-2'],
};

export const ICONO_ADVERTENCIA: LucideIconData = {
  name: 'triangle-exclamation-point',
  size: 24,
  node: [
    [
      'path',
      {
        d: 'm21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3',
        key: 'wmoenq',
      },
    ],
    ['path', { d: 'M12 9v4', key: 'juzpu7' }],
    ['path', { d: 'M12 17h.01', key: 'p32p05' }],
  ],
  aliases: ['alert-triangle', 'triangle-alert'],
};

export const ICONO_PELIGRO: LucideIconData = {
  name: 'octagon-exclamation-point',
  size: 24,
  node: [
    ['path', { d: 'M12 16h.01', key: '1drbdi' }],
    ['path', { d: 'M12 8v4', key: '1got3b' }],
    [
      'path',
      {
        d: 'M15.312 2a2 2 0 0 1 1.414.586l4.688 4.688A2 2 0 0 1 22 8.688v6.624a2 2 0 0 1-.586 1.414l-4.688 4.688a2 2 0 0 1-1.414.586H8.688a2 2 0 0 1-1.414-.586l-4.688-4.688A2 2 0 0 1 2 15.312V8.688a2 2 0 0 1 .586-1.414l4.688-4.688A2 2 0 0 1 8.688 2z',
        key: '1fd625',
      },
    ],
  ],
  aliases: ['alert-octagon', 'octagon-alert'],
};

export const ICONO_INFORMACION: LucideIconData = {
  name: 'info',
  size: 24,
  node: [
    ['circle', { cx: '12', cy: '12', r: '10', key: '1mglay' }],
    ['path', { d: 'M12 16v-4', key: '1dtifu' }],
    ['path', { d: 'M12 8h.01', key: 'e9boi3' }],
  ],
};
