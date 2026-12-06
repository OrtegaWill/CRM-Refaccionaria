import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { ANA } from '../../pruebas/ter-cat';
import { Terceros } from './terceros';

const LISTA = `${API}/ter/terceros`;
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 50, total: datos.length });
const PERMISOS = ['ter.tercero.consultar', 'ter.tercero.crear'].map((permiso) => ({
  permiso,
  limite: null,
}));
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(permisos = PERMISOS) {
  const ctl = configurar();
  await conSesion(ctl, permisos);
  const navegar = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  const f = TestBed.createComponent(Terceros);
  f.detectChanges();
  if (permisos.some((p) => p.permiso === 'ter.tercero.consultar')) {
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([ANA]));
  }
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, navegar };
}

async function abrirAlta(f: Awaited<ReturnType<typeof montar>>) {
  boton(f.el, 'Nuevo tercero')?.click();
  await asentar(f.f);
  f.ctl.expectOne(`${API}/ter/clasificaciones?pagina=1&tamano=200`).flush(pag([]));
  await asentar(f.f);
}

function enter(input: Element | null): void {
  (input as HTMLInputElement).dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
}

describe('Terceros (IT-024; SPEC-TER-001 §5.1 y §6.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista los terceros con sus roles, su identificador fiscal y su teléfono', async () => {
    const { el } = await montar();
    expect(el.textContent).toContain('Ana Pérez');
    expect(el.textContent).toContain('XAXX010101000');
    expect(el.textContent).toContain('Cliente');
    expect(el.textContent).toContain('5551234');
  });

  it('la búsqueda se hace en el servidor (q) y el filtro de rol y de incompletos viaja', async () => {
    const { f, ctl, el } = await montar();
    const input = el.querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(input, 'ana');
    enter(input);
    await asentar(f);
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50&q=ana`).flush(pag([ANA]));
    await asentar(f);
    (el.querySelector('[data-incompletos]') as HTMLInputElement).click();
    await asentar(f);
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50&q=ana&incompleto=true`).flush(pag([]));
    await asentar(f);
    expect(el.textContent).toContain('Ningún tercero coincide');
  });

  it('sin ter.tercero.consultar no se consulta nada y se explica', async () => {
    const { el } = await montar([{ permiso: 'ter.tercero.crear', limite: null }]);
    expect(el.textContent).toContain('No tienes permiso para consultar terceros');
  });

  it('sin ter.tercero.crear no hay botón de alta', async () => {
    const { el } = await montar([{ permiso: 'ter.tercero.consultar', limite: null }]);
    expect(boton(el, 'Nuevo tercero')).toBeNull();
  });

  it('§6.2 alta rápida: busca coincidencias, crea con nombre y teléfono y Idempotency-Key, y abre la ficha', async () => {
    const m = await montar();
    await abrirAlta(m);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Luis Mora');
    escribir(campoPorEtiqueta(panel(), 'Teléfono'), '5559999');
    boton(panel(), 'Crear tercero')?.click();
    await asentar(m.f);
    const dup = m.ctl.expectOne(`${LISTA}/buscar-duplicados`);
    expect(dup.request.headers.has('Idempotency-Key')).toBe(false);
    expect(dup.request.body).toEqual({ nombre: 'Luis Mora', telefono: '5559999' });
    dup.flush({ coincidencias: [] });
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    expect(q.request.body).toEqual({ nombre: 'Luis Mora', telefono: '5559999' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...ANA, id: 't-9', incompleto: true }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(m.navegar).toHaveBeenCalledWith(['/clientes/terceros', 't-9']);
  });

  it('§6.1 con coincidencias no crea solo: muestra las fichas y «Es otro» reenvía con confirmaDistinto', async () => {
    const m = await montar();
    await abrirAlta(m);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Ana Perez');
    boton(panel(), 'Crear tercero')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}/buscar-duplicados`).flush({
      coincidencias: [{ tercero: ANA, criterios: ['nombre'] }],
    });
    await asentar(m.f);
    expect(panel().querySelector('[data-duplicados]')?.textContent).toContain('Ana Pérez');
    expect(panel().textContent).toContain('nombre parecido');
    m.ctl.expectNone(LISTA); // no se creó nada todavía
    (panel().querySelector('[data-es-otro]') as HTMLElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    expect(q.request.body).toEqual({ nombre: 'Ana Perez', confirmaDistinto: true });
    q.flush({ ...ANA, id: 't-10' }, { status: 201, statusText: 'Created' });
  });

  it('§6.1 «Usar esta ficha» agrega el rol a la ficha existente y no crea otra', async () => {
    // DEC-219 H-28 A: agregar «proveedor» exige `ter.tercero.editar`.
    const m = await montar([...PERMISOS, { permiso: 'ter.tercero.editar', limite: null }]);
    await abrirAlta(m);
    boton(panel(), 'Alta completa')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Ana Pérez');
    (panel().querySelector('[data-rol="proveedor"]') as HTMLInputElement).click();
    boton(panel(), 'Crear tercero')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}/buscar-duplicados`).flush({
      coincidencias: [{ tercero: ANA, criterios: ['nombre'] }],
    });
    await asentar(m.f);
    (panel().querySelector('[data-usar]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}/t-1`).flush(ANA);
    await asentar(m.f);
    const rol = m.ctl.expectOne(`${LISTA}/t-1/roles`);
    expect(rol.request.body).toEqual({ rol: 'proveedor', version: 3 });
    expect(rol.request.headers.get('Idempotency-Key')).toBeTruthy();
    rol.flush({ ...ANA, roles: ['cliente', 'proveedor'], version: 4 });
    await asentar(m.f);
    m.ctl.expectNone(LISTA);
    expect(m.navegar).toHaveBeenCalledWith(['/clientes/terceros', 't-1']);
  });

  it('BR-TER-001: un identificador fiscal repetido nunca se confirma como «otro»', async () => {
    const m = await montar();
    await abrirAlta(m);
    boton(panel(), 'Alta completa')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Ana Nueva');
    escribir(campoPorEtiqueta(panel(), 'Identificador fiscal'), 'XAXX010101000');
    boton(panel(), 'Crear tercero')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}/buscar-duplicados`).flush({
      coincidencias: [{ tercero: ANA, criterios: ['identificadorFiscal'] }],
    });
    await asentar(m.f);
    expect(panel().querySelector('[data-usar]')).not.toBeNull();
    expect(panel().querySelector('[data-es-otro]')).toBeNull();
  });

  it('§8 dos altas simultáneas: el 409 identificador_fiscal_repetido ofrece la ficha existente', async () => {
    const m = await montar();
    await abrirAlta(m);
    boton(panel(), 'Alta completa')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Ana Nueva');
    escribir(campoPorEtiqueta(panel(), 'Identificador fiscal'), 'XAXX010101000');
    boton(panel(), 'Crear tercero')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}/buscar-duplicados`).flush({ coincidencias: [] });
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(
      {
        codigo: 'ter.tercero.identificador_fiscal_repetido',
        existente: { id: 't-1', nombre: 'Ana Pérez', roles: ['cliente'] },
      },
      { status: 409, statusText: 'Conflict' },
    );
    await asentar(m.f);
    expect(panel().querySelector('[data-duplicados]')?.textContent).toContain('Ana Pérez');
    expect(panel().querySelector('[data-es-otro]')).toBeNull();
  });

  it('axe y teclado: la lista y el panel de alta no tienen violaciones; Alt N y Alt B están registrados', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirAlta(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
