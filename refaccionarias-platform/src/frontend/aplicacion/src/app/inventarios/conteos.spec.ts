import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  capa,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Conteos } from './conteos';

const URL = `${INV}/conteos?pagina=1&tamano=50`;
const CONTEO = {
  id: 'ct-1',
  folio: 'CT-0001',
  almacenId: 'al-1',
  tipo: 'completo',
  estado: 'abierto',
  abiertoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  abiertoEn: '2026-12-01T10:00:00-06:00',
  version: 1,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(
  p = ['inv.conteo.ejecutar', 'inv.existencia.consultar'],
  filas: object[] = [CONTEO],
) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Conteos);
  f.detectChanges();
  responderAlmacenes(ctl);
  if (p.some((x) => x.startsWith('inv.conteo') || x === 'inv.ajuste.autorizar'))
    ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Conteos (IT-030; SPEC-INV-002 §5.1, FR-INV-008)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista folio, almacén, tipo y estado; el folio abre la ficha', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('CT-0001');
    expect(m.el.textContent).toContain('Abierto');
    const nav = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    boton(m.el, 'Abrir conteo CT-0001')?.click();
    expect(nav).toHaveBeenCalledWith(['/existencias/conteos', 'ct-1']);
  });

  it('sin conteos invita a abrir uno', async () => {
    const m = await montar(undefined, []);
    expect(m.el.textContent).toContain('Todavía no hay conteos');
  });

  it('abrir un conteo completo: cuerpo exacto con Idempotency-Key; error de producto en otro conteo', async () => {
    const m = await montar();
    const nav = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    boton(m.el, 'Abrir conteo')?.click();
    await asentar(m.f);
    boton(panel(), 'Abrir conteo')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Elige el almacén');
    m.ctl.expectNone(`${INV}/conteos`);
    (panel().querySelector('app-selector-almacen [role="combobox"]') as HTMLElement).click();
    await asentar(m.f);
    (capa().querySelector('[role="option"]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === `${INV}/ubicaciones`).flush(pagina([], 200));
    await asentar(m.f);
    boton(panel(), 'Abrir conteo')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/conteos`);
    expect(q.request.body).toEqual({ almacenId: 'al-1', tipo: 'completo' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(
      { codigo: 'inv.conteo.producto_en_otro_conteo', conteoId: 'ct-0' },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(panel().querySelector('[data-conteo-en-curso]')?.textContent).toContain('ct-0');
    boton(panel(), 'Abrir conteo')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/conteos`).flush({ ...CONTEO, id: 'ct-2', folio: 'CT-0002' });
    await asentar(m.f);
    expect(nav).toHaveBeenCalledWith(['/existencias/conteos', 'ct-2']);
  });

  it('CP-INV-62: si el otro conteo está cerrado, dice que se autorice o cancele primero', async () => {
    const m = await montar();
    boton(m.el, 'Abrir conteo')?.click();
    await asentar(m.f);
    (panel().querySelector('app-selector-almacen [role="combobox"]') as HTMLElement).click();
    await asentar(m.f);
    (capa().querySelector('[role="option"]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === `${INV}/ubicaciones`).flush(pagina([], 200));
    boton(panel(), 'Abrir conteo')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos`)
      .flush(
        { codigo: 'inv.conteo.producto_en_otro_conteo', conteoId: 'ct-0', estado: 'cerrado' },
        { status: 422, statusText: 'x' },
      );
    await asentar(m.f);
    expect(panel().querySelector('[data-conteo-en-curso]')?.textContent).toContain(
      'Autorice o cancele primero el conteo ct-0',
    );
  });

  it('un conteo cíclico sin productos ni ubicación no se envía', async () => {
    const m = await montar();
    boton(m.el, 'Abrir conteo')?.click();
    await asentar(m.f);
    (panel().querySelector('app-selector-almacen [role="combobox"]') as HTMLElement).click();
    await asentar(m.f);
    (capa().querySelector('[role="option"]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === `${INV}/ubicaciones`).flush(pagina([], 200));
    (panel().querySelectorAll('ui-selector [role="combobox"]')[1] as HTMLElement).click();
    await asentar(m.f);
    (capa().querySelectorAll('[role="option"]')[1] as HTMLElement).click();
    await asentar(m.f);
    boton(panel(), 'Abrir conteo')?.click();
    await asentar(m.f);
    expect(panel().querySelector('[data-error-alcance]')?.textContent).toContain(
      'productos o una ubicación',
    );
    m.ctl.expectNone(`${INV}/conteos`);
  });

  it('el filtro de estado va al servidor', async () => {
    const m = await montar();
    (m.el.querySelectorAll('ui-selector [role="combobox"]')[1] as HTMLElement).click();
    await asentar(m.f);
    (
      Array.from(capa().querySelectorAll('[role="option"]')).find((o) =>
        o.textContent?.includes('Cerrado'),
      ) as HTMLElement
    ).click();
    await asentar(m.f);
    m.ctl.expectOne(`${URL}&estado=cerrado`).flush(pagina([]));
  });

  it('quien solo autoriza ve los conteos pero no puede abrirlos; sin ninguno de los dos permisos no se pide nada', async () => {
    const m = await montar(['inv.ajuste.autorizar']);
    expect(m.el.querySelector('[data-nuevo]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const s = await montar(['inv.existencia.consultar']);
    expect(s.el.textContent).toContain('No tienes permiso');
    s.ctl.expectNone((r) => r.url.startsWith(`${INV}/conteos`));
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Abrir conteo')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
