import { TestBed } from '@angular/core/testing';
import { FilasServicio } from '@ui/pesados';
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
} from '../../../pruebas/aplicacion';
import { Series } from './series';

const LISTA = `${API}/core/series`;
const S = {
  id: 's-1',
  sucursalId: 'suc1',
  tipoDocumento: 'venta',
  prefijo: 'V',
  siguiente: 10,
  longitud: 6,
  activa: true,
  version: 4,
};
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 50, total: datos.length });
const ficha = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar() {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl, [{ permiso: 'core.folio.administrar', limite: null }]);
  const f = TestBed.createComponent(Series);
  f.detectChanges();
  ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([S]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Series de folios (IT-020, alcance 7; SPEC-CORE-002 §5.1 y §6.2)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las series de la sucursal', async () => {
    const { el } = await montar();
    expect(el.textContent).toContain('venta');
    expect(el.textContent).toContain('Activa');
  });

  it('alta: POST con tipoDocumento, prefijo, siguiente y longitud (sin sucursal) y Idempotency-Key', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Nueva serie')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Tipo de documento'), 'cotizacion');
    escribir(campoPorEtiqueta(ficha(), 'Prefijo'), 'C');
    escribir(campoPorEtiqueta(ficha(), 'Siguiente folio'), '1');
    escribir(campoPorEtiqueta(ficha(), 'Longitud'), '5');
    boton(ficha(), 'Crear serie')?.click();
    await asentar(f);
    const q = ctl.expectOne(LISTA);
    expect(q.request.body).toEqual({
      tipoDocumento: 'cotizacion',
      prefijo: 'C',
      siguiente: 1,
      longitud: 5,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...S, id: 's-2' }, { status: 201, statusText: 'Created' });
    await asentar(f);
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([S]));
  });

  it('serie repetida (422) se explica', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Nueva serie')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Tipo de documento'), 'venta');
    boton(ficha(), 'Crear serie')?.click();
    await asentar(f);
    ctl.expectOne(LISTA).flush({ codigo: 'core.serie.repetida' }, { status: 422, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('Ya hay una serie');
  });

  it('siguiente nunca hacia atrás: se rechaza en el cliente sin llamar al servidor', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar la serie de venta')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Siguiente folio'), '5');
    boton(ficha(), 'Guardar cambios')?.click();
    await asentar(f);
    ctl.expectNone(`${LISTA}/s-1`);
    expect(ficha().textContent).toContain('no puede ser menor que el actual');
  });

  it('edición: PUT con solo lo que cambió y la version; siguiente solo si se adelanta', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar la serie de venta')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Prefijo'), 'VT');
    escribir(campoPorEtiqueta(ficha(), 'Siguiente folio'), '20');
    boton(ficha(), 'Guardar cambios')?.click();
    await asentar(f);
    const q = ctl.expectOne(`${LISTA}/s-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ prefijo: 'VT', siguiente: 20, version: 4 });
    q.flush({ ...S, prefijo: 'VT', siguiente: 20, version: 5 });
    await asentar(f);
    expect(ficha().querySelector('[data-ayuda-siguiente]')?.textContent).toContain('20');
  });

  it('si solo cambia el prefijo, el PUT no manda siguiente', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar la serie de venta')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Prefijo'), 'VT');
    boton(ficha(), 'Guardar cambios')?.click();
    await asentar(f);
    const q = ctl.expectOne(`${LISTA}/s-1`);
    expect(q.request.body).toEqual({ prefijo: 'VT', version: 4 });
    q.flush({ ...S, prefijo: 'VT', version: 5 });
  });

  it('retroceso rechazado por el servidor (422) y 409 por versión tienen su mensaje', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar la serie de venta')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Prefijo'), 'X');
    boton(ficha(), 'Guardar cambios')?.click();
    await asentar(f);
    ctl
      .expectOne(`${LISTA}/s-1`)
      .flush({ codigo: 'core.serie.retroceso_no_permitido' }, { status: 422, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('no puede ser menor');
    boton(ficha(), 'Guardar cambios')?.click();
    await asentar(f);
    ctl
      .expectOne(`${LISTA}/s-1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('Otra persona cambió');
  });

  it('no hay forma de pedir un folio desde la pantalla', async () => {
    const { ctl, el } = await montar();
    expect(
      Array.from(el.querySelectorAll('button')).some((b) => /folio/i.test(b.textContent ?? '')),
    ).toBe(false);
    ctl.expectNone((r) => /folio/.test(r.url) && !r.url.includes('/series'));
  });

  it('criterio 7: axe sin violaciones', async () => {
    const { f, el } = await montar();
    expect(await violacionesAxe(el)).toEqual([]);
    boton(el, 'Nueva serie')?.click();
    await asentar(f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
  it('IT-485: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const { f, ctl, el } = await montar();
    expect(el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    f.detectChanges();
    ctl.expectOne(`${LISTA}?pagina=1&tamano=13`).flush(pag([]));
    await asentar(f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    f.detectChanges();
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([]));
    await asentar(f);
  });
});
