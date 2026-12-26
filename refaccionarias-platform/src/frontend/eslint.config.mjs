// @ts-check
import eslint from '@eslint/js';
import { defineConfig } from 'eslint/config';
import tseslint from 'typescript-eslint';
import angular from 'angular-eslint';

/**
 * Frontera de la biblioteca `ui` (arquitectura-modular.md §8, IT-002 P2, criterio 3):
 * `ui` es el Design System y no conoce el negocio. No puede importar de `nucleo`, de la
 * aplicación ni de ninguna biblioteca de módulo. La prueba herramientas/frontera-ui.prueba.mjs
 * comprueba que estas reglas detectan cada violación.
 */
export const patronesProhibidosEnUi = [
  {
    group: ['@nucleo', '@nucleo/*', '**/nucleo', '**/nucleo/**'],
    message: 'La biblioteca ui no puede importar de nucleo (IT-002, P2).',
  },
  {
    group: [
      '@aplicacion',
      '@aplicacion/*',
      '**/aplicacion/**',
      '@pos',
      '@pos/*',
      '@terceros',
      '@terceros/*',
      '@catalogo',
      '@catalogo/*',
      '@inventarios',
      '@inventarios/*',
      '@compras',
      '@compras/*',
      '@ventas',
      '@ventas/*',
      '@finanzas',
      '@finanzas/*',
      '@crm',
      '@crm/*',
      '@reportes',
      '@reportes/*',
      '@fiscal',
      '@fiscal/*',
      '@taller',
      '@taller/*',
      '@portal',
      '@portal/*',
      '**/bibliotecas/pos/**',
      '**/bibliotecas/terceros/**',
      '**/bibliotecas/catalogo/**',
      '**/bibliotecas/inventarios/**',
      '**/bibliotecas/compras/**',
      '**/bibliotecas/ventas/**',
      '**/bibliotecas/finanzas/**',
      '**/bibliotecas/crm/**',
      '**/bibliotecas/reportes/**',
      '**/bibliotecas/fiscal/**',
      '**/bibliotecas/taller/**',
      '**/bibliotecas/portal/**',
    ],
    message:
      'La biblioteca ui no puede importar de la aplicación ni de módulos de negocio (regla dura 2).',
  },
];

/** Cualquier ruta relativa que sale de la carpeta de ui (los archivos de ui están a dos niveles de su raíz). */
export const patronSalirDeUi = {
  group: ['../../*', '../../**'],
  message: 'Una ruta relativa no puede salir de la biblioteca ui.',
};

/**
 * Separación de la sucursal y el portal central (IT-635): son dos aplicaciones. La de la sucursal no importa el portal y
 * el portal no arranca con la sesión, la autorización ni la identidad de PC de la sucursal.
 */
export const patronesProhibidosEnAplicacion = [
  {
    group: [
      '@portal',
      '@portal/*',
      '**/bibliotecas/portal',
      '**/bibliotecas/portal/**',
      '**/portal/src/**',
    ],
    message: 'La aplicación de la sucursal no importa el portal central (IT-635).',
  },
];
/**
 * Lo que el portal no importa de nucleo, por alias y por ruta relativa (SPEC-SYN-003 §6, IT-641).
 * `formato` sigue permitido (D1); el barril relativo se cierra con regex (D2): `**\/nucleo` cerraría también `formato`.
 */
export const patronesProhibidosEnPortal = [
  {
    group: [
      '@nucleo/sesion/*',
      '@nucleo/autorizacion/*',
      '@nucleo/dispositivo/*',
      '@nucleo/actualizacion/*',
      '**/nucleo/sesion',
      '**/nucleo/sesion/**',
      '**/nucleo/autorizacion',
      '**/nucleo/autorizacion/**',
      '**/nucleo/dispositivo',
      '**/nucleo/dispositivo/**',
      '**/nucleo/actualizacion',
      '**/nucleo/actualizacion/**',
      '**/aplicacion/**',
    ],
    message: 'El portal no arranca con la sesión ni la autorización de la sucursal (IT-635).',
  },
  {
    regex: '(^|/)nucleo(/index)?$',
    message: 'El portal no importa el barril de nucleo por ruta relativa (IT-641).',
  },
];

export default defineConfig([
  { ignores: ['dist/**', '.angular/**', 'node_modules/**', 'herramientas/**'] },
  {
    files: ['**/*.ts'],
    extends: [
      eslint.configs.recommended,
      tseslint.configs.recommended,
      tseslint.configs.stylistic,
      angular.configs.tsRecommended,
    ],
    processor: angular.processInlineTemplates,
    rules: {
      '@angular-eslint/directive-selector': [
        'error',
        { type: 'attribute', prefix: ['app', 'ui'], style: 'camelCase' },
      ],
      '@angular-eslint/component-selector': [
        'error',
        { type: 'element', prefix: ['app', 'ui'], style: 'kebab-case' },
      ],
    },
  },
  {
    // Componentes que mejoran un elemento nativo (button, kbd): selector de atributo.
    files: [
      'bibliotecas/ui/boton/boton.ts',
      'bibliotecas/ui/tecla/tecla.ts',
      'bibliotecas/ui/iconos/icono.ts',
    ],
    rules: {
      '@angular-eslint/component-selector': [
        'error',
        { type: 'attribute', prefix: 'ui', style: 'camelCase' },
      ],
    },
  },
  {
    files: ['bibliotecas/ui/**/*.ts'],
    rules: {
      'no-restricted-imports': [
        'error',
        { patterns: [...patronesProhibidosEnUi, patronSalirDeUi] },
      ],
    },
  },
  {
    files: ['aplicacion/**/*.ts', 'bibliotecas/nucleo/**/*.ts'],
    rules: { 'no-restricted-imports': ['error', { patterns: patronesProhibidosEnAplicacion }] },
  },
  {
    files: ['portal/**/*.ts', 'bibliotecas/portal/**/*.ts'],
    rules: {
      'no-restricted-imports': [
        'error',
        {
          paths: [
            { name: '@nucleo', message: 'El portal no importa el barril de nucleo (IT-635).' },
          ],
          patterns: patronesProhibidosEnPortal,
        },
      ],
    },
  },
  {
    files: ['**/*.html'],
    extends: [angular.configs.templateRecommended, angular.configs.templateAccessibility],
    rules: {},
  },
]);
