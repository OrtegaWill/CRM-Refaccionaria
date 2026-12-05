import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { boton, capa, conSesion, configurar, escribir, limpiar } from '../../pruebas/aplicacion';
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import { DialogoDeCliente, DialogoDeEspera } from './dialogos-venta';

/** IT-296, B1 (diseno-interfaz §5 y §7): Enter en «Buscar cliente» actúa solo sobre lo que se buscó. */
const URL = '/api/v1/ter/terceros';
const JULIA = { ...ANA, id: 't-julia', nombre: 'Julia de prueba' };
const JUAN = { ...ANA, id: 't-juan', nombre: 'Juan Prueba' };
const esperar = (ms = 20) => new Promise((r) => setTimeout(r, ms));

async function abrir() {
  const ctl = configurar([], { banderas: { venPos: true } });
  await conSesion(ctl, permisos('ven.venta.crear'));
  const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(DialogoDeCliente, {
    titulo: 'Cliente',
  });
  const cierres: unknown[] = [];
  ref.cerrado.subscribe((r) => cierres.push(r));
  await esperar();
  const campo = capa().querySelector('ui-busqueda input') as HTMLInputElement;
  const enter = () =>
    campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
  const pedidos = () => ctl.match((r) => r.url === URL);
  // Deja pintados los resultados de una búsqueda anterior.
  escribir(campo, 'Ju');
  await esperar(400);
  pedidos()[0]!.flush(pagina([JULIA]));
  await esperar();
  return { campo, enter, pedidos, cierres };
}

describe('IT-296 B1: Enter en «Buscar cliente»', () => {
  afterEach(() => limpiar());

  it('con la respuesta a tiempo elige el primero de lo buscado', async () => {
    const { campo, enter, pedidos, cierres } = await abrir();
    escribir(campo, 'Juan P');
    enter();
    await esperar();
    pedidos()[0]!.flush(pagina([JUAN]));
    await esperar();
    expect(cierres).toEqual([{ cliente: { id: 't-juan', nombre: 'Juan Prueba' } }]);
  });

  it('Enter repetido: la respuesta atrasada no elige de la búsqueda anterior', async () => {
    const { campo, enter, pedidos, cierres } = await abrir();
    escribir(campo, 'Juan P');
    enter();
    await esperar();
    enter();
    await esperar();
    const [primera, segunda] = pedidos();
    primera!.flush(pagina([JUAN]));
    await esperar();
    expect(cierres).toEqual([]);
    segunda!.flush(pagina([JUAN]));
    await esperar();
    expect(cierres).toEqual([{ cliente: { id: 't-juan', nombre: 'Juan Prueba' } }]);
  });

  it('si se sigue escribiendo y ya salió otra búsqueda, no elige de la lista vieja', async () => {
    const { campo, enter, pedidos, cierres } = await abrir();
    escribir(campo, 'Juan P');
    enter();
    await esperar();
    const [delEnter] = pedidos();
    escribir(campo, 'Juan Pr');
    await esperar(400);
    delEnter!.flush(pagina([JUAN]));
    await esperar();
    expect(cierres).toEqual([]);
  });

  it('si se sigue escribiendo antes de que salga otra búsqueda, tampoco elige', async () => {
    const { campo, enter, pedidos, cierres } = await abrir();
    escribir(campo, 'Juan P');
    enter();
    await esperar();
    escribir(campo, 'Juan Pr');
    pedidos()[0]!.flush(pagina([JUAN]));
    await esperar();
    expect(cierres).toEqual([]);
  });
});

describe('IT-328 T2, diseño §4 y §8: recuperar una venta en espera no se interrumpe', () => {
  afterEach(() => limpiar());
  const LISTA = '/api/v1/pos/ventas-espera';
  const VENTA = {
    id: 've-1',
    etiqueta: 'Don Prueba',
    lineas: [{}],
    cliente: null,
    creadaPor: { id: 'u', nombre: 'Vendedora de prueba' },
    creadaEn: '2026-12-02T09:00:00-06:00',
  };

  it('con la recuperación en vuelo, ni Esc ni la X ni «Cerrar» cierran; al responder se entrega la venta', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('ven.venta.crear'));
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(DialogoDeEspera, {
      titulo: 'Ventas en espera',
    });
    const cierres: unknown[] = [];
    ref.cerrado.subscribe((r) => cierres.push(r));
    await esperar();
    ctl.expectOne((r) => r.url === LISTA).flush(pagina([VENTA]));
    await esperar();
    boton(capa(), 'Recuperar Don Prueba')!.click();
    await esperar();
    const pedido = ctl.expectOne(`${LISTA}/ve-1`);
    capa()
      .querySelector('.ui-dialogo')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    (capa().querySelector('button[aria-label="Cerrar"]') as HTMLButtonElement).click();
    const cerrar = Array.from(capa().querySelectorAll('button')).find(
      (b) => b.textContent?.trim() === 'Cerrar',
    )!;
    expect(cerrar.disabled).toBe(true);
    cerrar.click();
    await esperar();
    expect(cierres).toEqual([]);
    pedido.flush(VENTA);
    await esperar();
    expect(cierres).toEqual([VENTA]);
  });
});
