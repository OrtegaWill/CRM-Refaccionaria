import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, capa, conSesion, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { RecomendacionesAnteriores } from './recomendaciones-anteriores';

/** Datos ficticios. */
const EXPEDIENTE = `${TAL}/unidades/u-1/expediente?pagina=1&tamano=20`;
const DE_OTRA = {
  hallazgoId: 'h-1',
  ordenId: 'o-0',
  folio: 'S-000000',
  descripcion: 'Cambiar amortiguadores',
  gravedad: null,
  fecha: '2026-11-20T10:00:00Z',
};
const DE_ESTA = { ...DE_OTRA, hallazgoId: 'h-2', ordenId: 'o-1', descripcion: 'De esta orden' };
const expediente = (recomendaciones: object[]) => ({
  unidad: { id: 'u-1', identificador: 'ECO-1', descripcion: 'Unidad', medidaUso: 'km' },
  ordenes: { datos: [], total: 0, pagina: 1, tamano: 20 },
  recomendaciones,
  garantias: [],
});

async function montar() {
  const ctl = configurarTaller();
  await conSesion(
    ctl,
    permisosTal('tal.orden.consultar', 'tal.orden.consultar_todas', 'tal.presupuesto.elaborar'),
  );
  const f = TestBed.createComponent(RecomendacionesAnteriores);
  f.componentRef.setInput('orden', { ...ORDEN, estado: 'enDiagnostico', version: 3 });
  const avisos: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(EXPEDIENTE).flush(expediente([DE_OTRA, DE_ESTA]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, avisos };
}

describe('Recomendaciones de órdenes anteriores (IT-602; SPEC-TAL-002 §6.1, atender)', () => {
  afterEach(() => limpiar());

  it('lista solo las de otras órdenes y atiende con { ordenId } tras confirmar', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-recomendacion="h-1"]')!.textContent).toContain('S-000000');
    expect(m.el.querySelector('[data-recomendacion="h-2"]')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
    m.el.querySelector<HTMLButtonElement>('[data-atender]')!.click();
    await asentar(m.f);
    m.ctl.expectNone(`${TAL}/hallazgos/h-1/atender`);
    const confirmar = [...capa().querySelectorAll('button')].find(
      (b) => b.textContent?.trim() === 'Atender',
    )!;
    confirmar.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${TAL}/hallazgos/h-1/atender`);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({ ordenId: 'o-1' });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ hallazgo: { ...DE_OTRA, estado: 'atendido' }, ordenVersion: 4 });
    await asentar(m.f);
    m.ctl.expectOne(EXPEDIENTE).flush(expediente([DE_ESTA]));
    await asentar(m.f);
    expect(m.avisos).toEqual([null]);
    expect(m.el.querySelector('[data-atendida]')!.textContent).toContain('quedó atendida');
    expect(m.el.querySelector('[data-recomendacion="h-1"]')).toBeNull();
  });

  it('sin recomendaciones de otras órdenes no se ve nada', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.consultar_todas', 'tal.presupuesto.elaborar'));
    const f = TestBed.createComponent(RecomendacionesAnteriores);
    f.componentRef.setInput('orden', { ...ORDEN, version: 3 });
    f.detectChanges();
    await asentar(f);
    ctl.expectOne(EXPEDIENTE).flush(expediente([DE_ESTA]));
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('section')).toBeNull();
  });
});
