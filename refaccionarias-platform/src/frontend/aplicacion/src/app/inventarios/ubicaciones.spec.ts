import { TestBed } from '@angular/core/testing';
import {
  asentar,
  boton,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { ALMACEN_A, INV } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Almacenes } from './almacenes';

const UBICACION = {
  id: 'ub-1',
  almacenId: 'al-1',
  padreId: null,
  nivel: 'zona',
  clave: 'Z1',
  nombre: 'Zona de prueba',
  activo: true,
  version: 4,
};
const LISTA = `${INV}/ubicaciones?pagina=1&tamano=200&almacenId=al-1`;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

describe('Ubicaciones (IT-162; SPEC-INV-001 §5.1, FR-INV-001)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir() {
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.existencia.consultar', 'core.sucursal.administrar'));
    const f = TestBed.createComponent(Almacenes);
    f.detectChanges();
    ctl.expectOne(`${INV}/almacenes?pagina=1&tamano=50`).flush(pagina([ALMACEN_A]));
    await asentar(f);
    boton(f.nativeElement, 'Ubicaciones de Almacén de prueba uno')?.click();
    await asentar(f);
    ctl.expectOne(LISTA).flush(pagina([UBICACION], 200));
    await asentar(f);
    return { ctl, esperar: () => asentar(f) };
  }

  it('IT-1315: la tabla va dentro de .tabla-desplazable, con sus columnas y botones', async () => {
    await abrir();
    const tabla = panel().querySelector('table[data-ubicaciones]') as HTMLTableElement;
    expect(tabla).not.toBeNull();
    // El marco que se desplaza es el padre directo de la tabla y está dentro del panel (no el cuerpo del panel).
    const marco = tabla.parentElement as HTMLElement;
    expect(marco.classList.contains('tabla-desplazable')).toBe(true);
    expect(panel().contains(marco)).toBe(true);
    expect([...tabla.querySelectorAll('thead th')].map((th) => th.textContent?.trim())).toEqual([
      'Clave',
      'Nombre',
      'Nivel',
      'Estado',
      'Acciones',
    ]);
    expect(boton(marco, 'Desactivar Zona de prueba')).not.toBeNull();
  });

  for (const [caso, fallar] of [
    ['se pierde la respuesta', { red: true }],
    ['choca la versión', { red: false }],
  ] as const) {
    it(`H5: si al desactivar ${caso}, vuelve a leer la lista y conserva el error`, async () => {
      const m = await abrir();
      boton(panel(), 'Desactivar Zona de prueba')?.click();
      await m.esperar();
      const q = m.ctl.expectOne(`${INV}/ubicaciones/ub-1`);
      if (fallar.red) q.error(new ProgressEvent('error'));
      else q.flush({ codigo: 'core.concurrencia.version' }, { status: 409, statusText: 'x' });
      await m.esperar();
      m.ctl.expectOne(LISTA).flush(pagina([{ ...UBICACION, version: 5 }], 200));
      await m.esperar();
      expect(panel().querySelector('[data-error]')).not.toBeNull();
      boton(panel(), 'Desactivar Zona de prueba')?.click();
      await m.esperar();
      expect(m.ctl.expectOne(`${INV}/ubicaciones/ub-1`).request.body).toEqual({
        activo: false,
        version: 5,
      });
    });
  }
});
