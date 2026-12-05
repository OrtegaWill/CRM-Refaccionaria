import { TestBed } from '@angular/core/testing';
import { API, asentar, boton, conSesion, limpiar } from '../../pruebas/aplicacion';
import { ANA, configurarConRuta } from '../../pruebas/ter-cat';
import { TerceroFicha } from './tercero-ficha';

const T = `${API}/ter/terceros/t-1`;
const vacia = { datos: [], pagina: 1, tamano: 200, total: 0 };
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function abrir(pestana: string, recurso: string, nuevo: string) {
  const ctl = configurarConRuta('t-1');
  await conSesion(
    ctl,
    ['ter.tercero.consultar', 'ter.tercero.editar'].map((permiso) => ({ permiso, limite: null })),
  );
  const f = TestBed.createComponent(TerceroFicha);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(T).flush(ANA);
  ctl.expectOne(`${API}/ter/clasificaciones?pagina=1&tamano=200`).flush(vacia);
  await asentar(f);
  boton(f.nativeElement, pestana)?.click();
  await asentar(f);
  ctl.expectOne(`${T}/${recurso}?pagina=1&tamano=200&activo=true`).flush(vacia);
  await asentar(f);
  (f.nativeElement.querySelector(nuevo) as HTMLElement).click();
  await asentar(f);
  return { f, ctl };
}

const escapar = () =>
  document.body.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
  );

describe('Alta de dirección: K6, no se cierra con el envío en vuelo (SPEC-TER-001 §5.1)', () => {
  afterEach(() => limpiar());

  async function enviando() {
    const m = await abrir('Direcciones', 'direcciones', '[data-nueva]');
    const g = (globalThis as unknown as { ng: { getComponent(e: Element): unknown } }).ng;
    const form = g.getComponent(panel().querySelector('app-direccion-formulario') as Element);
    (form as { tipo: { set(v: string): void } }).tipo.set('entrega');
    boton(panel(), 'Crear dirección')?.click();
    await asentar(m.f);
    return { ...m, envio: m.ctl.expectOne(`${T}/direcciones`) };
  }

  it('con el alta pendiente, Esc, la X y «Cancelar» no cierran; al responder se cierra', async () => {
    const m = await enviando();
    const cancelar = boton(panel(), 'Cancelar') as HTMLButtonElement;
    expect(cancelar.disabled).toBe(true);
    escapar();
    boton(panel(), 'Cerrar')?.click();
    cancelar.click();
    await asentar(m.f);
    expect(panel()).not.toBeNull();
    m.envio.flush({ id: 'x-1' });
    await asentar(m.f);
    expect(panel()).toBeNull();
    m.ctl.expectOne(`${T}/direcciones?pagina=1&tamano=200&activo=true`).flush(vacia);
  });

  it('si el servidor rechaza, se puede volver a cerrar con Esc', async () => {
    const m = await enviando();
    m.envio.flush({ codigo: 'ter.x' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    escapar();
    await asentar(m.f);
    expect(panel()).toBeNull();
  });
});
