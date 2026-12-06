import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { NotificacionServicio } from '@ui';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { ANA } from '../../pruebas/ter-cat';
import { Terceros } from './terceros';

const LISTA = `${API}/ter/terceros`;
const PROVEEDOR = { ...ANA, roles: ['proveedor'] };
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

/** Abre el alta completa (rol «cliente» marcado, más los que se pidan) y llega hasta «Usar esta ficha». */
async function usarFichaExistente(permisos: readonly string[], masRoles: readonly string[] = []) {
  const ctl = configurar();
  await conSesion(
    ctl,
    permisos.map((permiso) => ({ permiso, limite: null })),
  );
  const navegar = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  const f = TestBed.createComponent(Terceros);
  f.detectChanges();
  ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush({
    datos: [PROVEEDOR],
    pagina: 1,
    tamano: 50,
    total: 1,
  });
  await asentar(f);
  boton(f.nativeElement as HTMLElement, 'Nuevo tercero')?.click();
  await asentar(f);
  ctl
    .expectOne(`${API}/ter/clasificaciones?pagina=1&tamano=200`)
    .flush({ datos: [], pagina: 1, tamano: 200, total: 0 });
  await asentar(f);
  boton(panel(), 'Alta completa')?.click();
  await asentar(f);
  escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Ana Pérez');
  for (const rol of masRoles)
    (panel().querySelector(`[data-rol="${rol}"]`) as HTMLInputElement).click();
  boton(panel(), 'Crear tercero')?.click();
  await asentar(f);
  ctl
    .expectOne(`${LISTA}/buscar-duplicados`)
    .flush({ coincidencias: [{ tercero: PROVEEDOR, criterios: ['nombre'] }] });
  await asentar(f);
  (panel().querySelector('[data-usar]') as HTMLElement).click();
  await asentar(f);
  ctl.expectOne(`${LISTA}/t-1`).flush(PROVEEDOR);
  await asentar(f);
  return { f, ctl, navegar };
}

describe('Alta de tercero sobre una ficha existente (IT-366; DEC-219 H-28 A)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('AC-TER-01: con crear sin editar, «Usar esta ficha» agrega el rol cliente al proveedor y abre su ficha', async () => {
    const m = await usarFichaExistente(['ter.tercero.consultar', 'ter.tercero.crear']);
    const rol = m.ctl.expectOne(`${LISTA}/t-1/roles`);
    expect(rol.request.body).toEqual({ rol: 'cliente', version: 3 });
    expect(rol.request.headers.get('Idempotency-Key')).toBeTruthy();
    rol.flush({ ...PROVEEDOR, roles: ['cliente', 'proveedor'], version: 4 });
    await asentar(m.f);
    m.ctl.expectNone(LISTA);
    expect(m.navegar).toHaveBeenCalledWith(['/clientes/terceros', 't-1']);
  });

  it('DEC-219 H-28 A: con crear sin editar no envía los demás roles y lo avisa', async () => {
    const m = await usarFichaExistente(
      ['ter.tercero.consultar', 'ter.tercero.crear'],
      ['prospecto'],
    );
    const rol = m.ctl.expectOne(`${LISTA}/t-1/roles`);
    expect(rol.request.body).toEqual({ rol: 'cliente', version: 3 });
    expect(panel().querySelector('[data-roles-sin-permiso]')?.textContent).toContain(
      'Al usar una ficha existente no se agregará el rol prospecto: no tienes permiso.',
    );
    rol.flush({ ...PROVEEDOR, roles: ['cliente', 'proveedor'], version: 4 });
    await asentar(m.f);
    m.ctl.expectNone(`${LISTA}/t-1/roles`);
    expect(TestBed.inject(NotificacionServicio).actual()?.texto).toBe(
      'Tercero abierto sin el rol prospecto: no tienes permiso para agregarlo.',
    );
    expect(m.navegar).toHaveBeenCalledWith(['/clientes/terceros', 't-1']);
  });

  it('con editar envía todos los roles sin aviso, y un 403 del servidor se dice sin navegar', async () => {
    const m = await usarFichaExistente(
      ['ter.tercero.consultar', 'ter.tercero.crear', 'ter.tercero.editar'],
      ['prospecto'],
    );
    expect(panel().querySelector('[data-roles-sin-permiso]')).toBeNull();
    m.ctl
      .expectOne(`${LISTA}/t-1/roles`)
      .flush({ ...PROVEEDOR, roles: ['cliente', 'proveedor'], version: 4 });
    await asentar(m.f);
    const otro = m.ctl.expectOne(`${LISTA}/t-1/roles`);
    expect(otro.request.body).toEqual({ rol: 'prospecto', version: 4 });
    otro.flush(
      { codigo: 'core.permiso.denegado', mensaje: 'No tiene permiso.' },
      { status: 403, statusText: 'Forbidden' },
    );
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')).not.toBeNull();
    expect(m.navegar).not.toHaveBeenCalled();
  });
});
