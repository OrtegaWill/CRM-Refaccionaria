import type { Route, Routes } from '@angular/router';
import { rutasCom } from '../compras/rutas';
import { SUBSECCIONES_CRM, rutasCrm } from '../crm/rutas';
import { rutasFin } from '../credito/rutas';
import { rutasInv } from '../inventarios/rutas';
import { SUBSECCIONES_TAL } from '../taller/rutas';
import { rutasVenPos } from '../ventas/rutas';
import type { DatosDeSubseccion } from './rutas';
import { rutasTerCat } from './rutas';
import { PRINCIPALES } from './seccion';

/**
 * Diseño 2026-12 (pedido del dueño): el rediseño no quita pantallas. Las pestañas principales de cada sección existen entre
 * sus subsecciones y las demás siguen ahí, en «Más opciones»; aquí se vigila que ninguna pestaña del prototipo apunte a una
 * subsección que ya no existe (y se quedaría fuera sin aviso).
 */
const todas = (rs: Routes): Route[] => rs.flatMap((r) => [r, ...todas(r.children ?? [])]);
const RUTAS = todas([
  ...rutasVenPos,
  ...rutasInv,
  ...rutasCom,
  ...rutasTerCat,
  ...rutasFin,
  ...rutasCrm,
]);

function subseccionesDe(raiz: string): readonly DatosDeSubseccion[] {
  // «Seguimiento» resuelve su lista al navegar (aparece «Por seguir» si hay fuentes): la completa es SUBSECCIONES_CRM.
  if (raiz === '/seguimiento') return SUBSECCIONES_CRM;
  // «Taller» está detrás de su bandera: su lista es SUBSECCIONES_TAL.
  if (raiz === '/taller') return SUBSECCIONES_TAL;
  const r = RUTAS.find(
    (x) =>
      x.data?.['raiz'] === raiz ||
      (x.path !== undefined && '/' + x.path === raiz && x.data?.['subsecciones']),
  );
  return (r?.data?.['subsecciones'] as readonly DatosDeSubseccion[] | undefined) ?? [];
}

describe('Pestañas principales del rediseño 2026-12', () => {
  it.each(Object.entries(PRINCIPALES))(
    '%s: cada pestaña principal es una subsección que existe y no se repite',
    (raiz, principales) => {
      const rutas = subseccionesDe(raiz).map((s) => s.ruta);
      expect(rutas.length, `sin subsecciones para ${raiz}`).toBeGreaterThan(principales.length);
      for (const p of principales) expect(rutas, `${raiz}: «${p}»`).toContain(p);
      expect(new Set(principales).size).toBe(principales.length);
    },
  );

  it('cada sección rediseñada tiene sus pestañas del prototipo (Caja muestra todas)', () => {
    expect(Object.keys(PRINCIPALES).sort()).toEqual(
      [
        '/catalogo',
        '/clientes',
        '/compras',
        '/credito',
        '/existencias',
        '/seguimiento',
        '/taller',
        '/ventas',
      ].sort(),
    );
  });
});
