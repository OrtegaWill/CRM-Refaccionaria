import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { CancelacionDeLaOrden } from './cancelacion';

const BASE = `${TAL}/ordenes/o-1`;

async function montar() {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.orden.consultar', 'tal.orden.cancelar'));
  const f = TestBed.createComponent(CancelacionDeLaOrden);
  f.componentRef.setInput('orden', { ...ORDEN, estado: 'autorizada', version: 5 });
  const canceladas: unknown[] = [];
  const avisos: (number | null)[] = [];
  f.componentInstance.cancelada.subscribe((o) => canceladas.push(o));
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, canceladas, avisos };
}
type Montado = Awaited<ReturnType<typeof montar>>;
const pulsar = async (m: Montado, selector: string) => {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
};
const poner = async (m: Montado, selector: string, valor: string) => {
  escribir(m.el.querySelector(selector), valor);
  await asentar(m.f);
};

describe('Cancelar la orden (IT-552; SPEC-TAL-004 §6.1 punto 9, BR-TAL-017, BR-TAL-021)', () => {
  afterEach(() => limpiar());

  it('pide motivo y manda el cuerpo exacto', async () => {
    const m = await montar();
    await poner(m, '[data-motivo]', 'no');
    await pulsar(m, '[data-confirmar-cancelacion]');
    expect(m.el.textContent).toContain('de 5 a 300');
    m.ctl.expectNone(`${BASE}/cancelar`);
    await poner(m, '[data-motivo]', 'El cliente desistió');
    expect(await violacionesAxe(m.el)).toEqual([]);
    await pulsar(m, '[data-confirmar-cancelacion]');
    const r = m.ctl.expectOne(`${BASE}/cancelar`);
    expect(r.request.body).toEqual({ motivo: 'El cliente desistió', version: 5 });
    r.flush({ ...ORDEN, estado: 'cancelada', version: 6 });
    await asentar(m.f);
    expect(m.canceladas).toHaveLength(1);
  });

  it('con consumo sin clasificar no cancela: se clasifica y después se pide de nuevo', async () => {
    const m = await montar();
    await poner(m, '[data-motivo]', 'El cliente desistió');
    await pulsar(m, '[data-confirmar-cancelacion]');
    m.ctl.expectOne(`${BASE}/cancelar`).flush(
      {
        codigo: 'BR-TAL-017',
        lineas: [{ lineaId: 'l-1', codigo: 'BAL-1', consumida: 2, sinClasificar: 1.5 }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.canceladas).toEqual([]);
    expect(m.el.querySelector('[data-sin-clasificar]')!.textContent).toContain('BAL-1');
    await pulsar(m, '[data-clasificar]');
    await pulsar(m, '[data-confirmar-clasificacion]');
    expect(m.el.textContent).toContain('al menos una');
    const s = m.el.querySelector<HTMLSelectElement>('[data-clasificacion]')!;
    s.value = 'cortesia';
    s.dispatchEvent(new Event('change'));
    await poner(m, '[data-cantidad]', '1.6');
    await poner(m, '[data-motivo-linea]', 'Atención al cliente');
    await pulsar(m, '[data-confirmar-clasificacion]');
    expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('BR-TAL-021');
    m.ctl.expectNone(`${BASE}/clasificar-consumo`);
    await poner(m, '[data-cantidad]', '1.5');
    await pulsar(m, '[data-confirmar-clasificacion]');
    const c = m.ctl.expectOne(`${BASE}/clasificar-consumo`);
    expect(c.request.body).toEqual({
      consumos: [
        { lineaId: 'l-1', cantidad: 1.5, clasificacion: 'cortesia', motivo: 'Atención al cliente' },
      ],
      version: 5,
    });
    c.flush({ consumos: [], estadoOrden: 'autorizada', version: 6 });
    await asentar(m.f);
    expect(m.avisos).toEqual([6]);
    expect(m.el.textContent).toContain('Pida de nuevo la cancelación');
  });

  it('anticipos con saldo: enseña los folios y no cancela', async () => {
    const m = await montar();
    await poner(m, '[data-motivo]', 'El cliente desistió');
    await pulsar(m, '[data-confirmar-cancelacion]');
    m.ctl
      .expectOne(`${BASE}/cancelar`)
      .flush(
        { codigo: 'tal.orden.anticipo_pendiente', folios: ['A-000001'] },
        { status: 422, statusText: 'x' },
      );
    await asentar(m.f);
    expect(m.el.querySelector('[data-anticipos]')!.textContent).toContain('A-000001');
    expect(m.canceladas).toEqual([]);
  });

  it('respuesta perdida: se repite con la misma clave', async () => {
    const m = await montar();
    await poner(m, '[data-motivo]', 'El cliente desistió');
    await pulsar(m, '[data-confirmar-cancelacion]');
    const a = m.ctl.expectOne(`${BASE}/cancelar`);
    a.flush(null, { status: 503, statusText: 'x' });
    await asentar(m.f);
    await pulsar(m, '[data-repetir-envio]');
    const b = m.ctl.expectOne(`${BASE}/cancelar`);
    expect(b.request.headers.get('Idempotency-Key')).toBe(a.request.headers.get('Idempotency-Key'));
    expect(b.request.body).toEqual(a.request.body);
  });
});
