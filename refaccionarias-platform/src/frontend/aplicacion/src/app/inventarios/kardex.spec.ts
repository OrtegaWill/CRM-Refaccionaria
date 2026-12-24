import { TestBed } from '@angular/core/testing';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, SALDO_A, configurarInv, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Existencias } from './existencias';

const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function abrirKardex() {
  const ctl = configurarInv();
  await conSesion(ctl, permisos('inv.existencia.consultar'));
  const f = TestBed.createComponent(Existencias);
  f.detectChanges();
  responderAlmacenes(ctl);
  ctl.expectOne(`${INV}/saldos?pagina=1&tamano=50`).flush(pagina([SALDO_A]));
  await asentar(f);
  boton(f.nativeElement as HTMLElement, 'Kardex de Concepto de prueba uno')?.click();
  await asentar(f);
  ctl.expectOne((r) => r.url === `${INV}/movimientos`).flush(pagina([]));
  await asentar(f);
  return { f, ctl };
}

describe('Filtro de fechas del kardex (IT-282; SPEC-INV-001 §5.1, DEC-218)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('DEC-218: «desde» y «hasta» el mismo día piden el día completo del equipo, con su último minuto', async () => {
    const m = await abrirKardex();
    escribir(campoPorEtiqueta(panel(), 'Desde'), '2026-12-01');
    escribir(campoPorEtiqueta(panel(), 'Hasta'), '2026-12-01');
    boton(panel(), 'Aplicar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${INV}/movimientos`);
    // Se arman con las partes locales: valen en cualquier zona del ejecutor.
    expect(q.request.params.get('desde')).toBe(new Date(2026, 11, 1, 0, 0, 0, 0).toISOString());
    expect(q.request.params.get('hasta')).toBe(
      new Date(2026, 11, 1, 23, 59, 59, 999).toISOString(),
    );
    q.flush(pagina([]));
  });

  it('diseño 2026-12: Desde y Hasta con calendario; «Hasta» antes de «Desde» o una fecha futura no consultan', async () => {
    const m = await abrirKardex();
    expect(panel().querySelectorAll('input[type="date"][data-calendario]').length).toBe(2);
    escribir(campoPorEtiqueta(panel(), 'Desde'), '2026-12-10');
    escribir(campoPorEtiqueta(panel(), 'Hasta'), '2026-12-01');
    await asentar(m.f);
    expect(panel().textContent).toContain('«Hasta» no puede ser antes de «Desde»');
    boton(panel(), 'Aplicar')?.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === `${INV}/movimientos`);
    escribir(campoPorEtiqueta(panel(), 'Desde'), '');
    escribir(campoPorEtiqueta(panel(), 'Hasta'), '2999-01-01');
    await asentar(m.f);
    expect(panel().textContent).toContain('no puede ser después de hoy');
    boton(panel(), 'Aplicar')?.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === `${INV}/movimientos`);
  });

  it('diseño 2026-12: una fecha a medias no se marca al escribir, pero sí al pulsar «Aplicar»', async () => {
    const m = await abrirKardex();
    escribir(campoPorEtiqueta(panel(), 'Desde'), '2026-1');
    await asentar(m.f);
    expect(panel().textContent).not.toContain('Escribe una fecha real');
    boton(panel(), 'Aplicar')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe una fecha real');
    m.ctl.expectNone((r) => r.url === `${INV}/movimientos`);
  });
});
