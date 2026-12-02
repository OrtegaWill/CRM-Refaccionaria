import { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { AUT, configurarAut, peticion } from '../../pruebas/aut';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { VinculosYNumeros } from './vinculos-y-numeros';

const VINCULO = {
  id: 'vi-1',
  conceptoId: 'k-1',
  parteReferenciaId: 'p-1',
  concepto: { codigo: 'COD-A1', nombre: 'Pieza de prueba aplica' },
  parte: { numero: 'PRUEBA-0001', descripcion: 'Parte de prueba' },
  tipoOpcion: 'original',
  activo: true,
  version: 2,
};
const ALTERNO = {
  id: 'na-1',
  conceptoId: 'k-1',
  numero: 'ALT 0001',
  numeroNormalizado: 'ALT0001',
  activo: true,
  version: 5,
};

async function montar(p = ['aut.compatibilidad.revisar']) {
  const ctl = configurarAut();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(VinculosYNumeros);
  f.detectChanges();
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  if (p.includes('aut.compatibilidad.revisar')) {
    expect(el.querySelector('[data-falta-filtro]')).not.toBeNull();
    (f.componentInstance as unknown as { conceptoId: WritableSignal<string> }).conceptoId.set(
      'k-1',
    );
    await asentar(f);
    peticion(ctl, 'vinculos', { conceptoId: 'k-1' }).flush(pagina([VINCULO]));
    peticion(ctl, 'numeros-alternos', { conceptoId: 'k-1' }).flush(pagina([ALTERNO]));
    await asentar(f);
  }
  return { f, ctl, el };
}

const enviar = (el: Element) =>
  (el as HTMLFormElement).dispatchEvent(new Event('submit', { cancelable: true }));

describe('Vínculos y números alternos (IT-032; SPEC-AUT-001 §5.1, FR-AUT-004)', () => {
  afterEach(limpiar);

  it('sin permiso lo dice y no pide nada', async () => {
    const m = await montar(['cat.producto.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para administrar vínculos');
    m.ctl.expectNone((r) => r.url.startsWith(AUT));
  });

  it('muestra los vínculos y los números alternos del producto, con el normalizado del servidor', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-vinculos]')?.textContent).toContain('PRUEBA-0001');
    expect(m.el.querySelector('[data-alternos]')?.textContent).toContain('ALT0001');
  });

  it('un número alterno nuevo manda solo conceptoId y numero: el normalizado lo calcula el servidor', async () => {
    const m = await montar();
    escribir(campoPorEtiqueta(m.el, 'Número alterno'), 'xy 12');
    enviar(m.el.querySelector('[data-form-alterno]') as Element);
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/numeros-alternos`);
    expect(q.request.body).toEqual({ conceptoId: 'k-1', numero: 'xy 12' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'aut.numero.repetido' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.textContent).toContain('ya está registrado');
  });

  it('un número vacío no se envía', async () => {
    const m = await montar();
    enviar(m.el.querySelector('[data-form-alterno]') as Element);
    await asentar(m.f);
    expect(m.el.textContent).toContain('Escribe el número.');
    m.ctl.expectNone((r) => r.method === 'POST');
  });

  it('desactivar un vínculo es un PUT con activo falso y version; nada se borra', async () => {
    const m = await montar();
    boton(m.el, 'Desactivar el vínculo PRUEBA-0001')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/vinculos/vi-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ activo: false, version: 2 });
    q.flush({ ...VINCULO, activo: false });
    await asentar(m.f);
    peticion(m.ctl, 'vinculos').flush(pagina([]));
    peticion(m.ctl, 'numeros-alternos').flush(pagina([]));
  });

  it('desactivar un número alterno: PUT con activo falso y version', async () => {
    const m = await montar();
    boton(m.el, 'Desactivar el número alterno ALT 0001')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/numeros-alternos/na-1`);
    expect(q.request.body).toEqual({ activo: false, version: 5 });
    q.flush(ALTERNO);
    await asentar(m.f);
    peticion(m.ctl, 'vinculos').flush(pagina([]));
    peticion(m.ctl, 'numeros-alternos').flush(pagina([]));
  });

  it('vincular una parte sin elegirla lo dice y no envía', async () => {
    const m = await montar();
    enviar(m.el.querySelector('[data-form-vinculo]') as Element);
    await asentar(m.f);
    expect(m.el.textContent).toContain('Elige la parte.');
    m.ctl.expectNone((r) => r.method === 'POST');
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
