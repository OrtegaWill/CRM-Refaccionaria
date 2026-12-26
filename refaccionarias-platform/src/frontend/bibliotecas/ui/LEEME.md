# bibliotecas/ui — Design System (resumen de una página)

Componentes de pantalla comunes. Reglas visuales: `EXP/04-architecture/diseno-interfaz.md`; colores y medidas solo de
`tokens/tokens.css` (ni hex ni rgb fuera de ese archivo).

## Dos barriles

- `@ui` (`index.ts`): ligeros; los puede importar cualquier pantalla. Exportar aquí no infla el paquete inicial mientras
  el código de arranque no use el componente (se elimina lo que no se usa).
- `@ui/pesados` (`pesados.ts`): tabla, selector, búsqueda, segmentado, pestañas y contador. Solo desde carga diferida:
  arrastran el CDK.

## Piezas del diseño 2026-12 (IT-837)

- `<ui-indicadores [etiqueta]>`: franja de indicadores (rejilla, dos por renglón en celular). Con `etiqueta` es una
  región con nombre; sin ella, solo la rejilla.
- `<ui-indicador titulo cifra nota acento>` (`TarjetaIndicador`): título, cifra y nota. La cifra puede proyectarse
  (`<ui-indicador titulo="Total"><span data-total>…</span></ui-indicador>`). La nota se pinta si llega, aunque sea vacía.
  `<a ui-indicador [routerLink]>cifra</a>` es la variante enlace de Inicio (más alta, borde al pasar, foco visible).
  Lo usan Inicio, Ventas, Administración, Catálogo, Compras, Crédito, CRM, Existencias, Clientes, Taller y la factura global.
- `panel/panel-detalle.css`: aspecto del detalle en el panel lateral (`.resumen`, `.tabla-simple`, `.acciones`). No es
  componente: la pantalla la agrega a sus `styleUrls` con ruta relativa (cotizaciones, documentos, devolución y anticipo).

## Iconos (IT-882)

- `<svg [uiIcono]="icono" size="1.15em" aria-hidden="true">` (`iconos/icono.ts`): dibuja un icono de Lucide a partir de
  sus datos (`LucideIconData`) o de su componente (`LucideX`, por su `static icon`). Mismo SVG y clases
  (`lucide lucide-<nombre>`) que `LucideDynamicIcon`. Lo usan `ui-boton`, `ui-campo` y `ui-aviso`.
- Datos fijos de `ui-aviso`: `iconos/iconos-de-aviso.ts` (copiados de Lucide, ISC).

## Trampas

- `@lucide/angular` es un solo módulo: cualquier importe de un **valor** suyo desde el código de arranque mete al
  paquete inicial todos los iconos de la aplicación (~115 kB). En `bibliotecas/ui` ligero, solo `import type` y
  `uiIcono`; los componentes de icono, solo desde pantallas diferidas.

- Tope del paquete inicial 500 kB (DEC-317); tras IT-882 queda cerca de 394 kB. Los estilos van en el componente, nunca
  en `styles.css`.
- Los nombres de clase `TarjetaIndicador` y `FranjaIndicadores` evitan chocar con la interfaz local `Indicador` de las
  pantallas.
- Pruebas de esta carpeta: `ng test aplicacion --include='../../bibliotecas/ui/<carpeta>/<archivo>.spec.ts'`.
