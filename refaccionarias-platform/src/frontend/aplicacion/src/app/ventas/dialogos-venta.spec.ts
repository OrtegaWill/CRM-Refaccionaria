import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import {
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import {
  DialogoDeAjuste,
  DialogoDeCliente,
  DialogoDeEspera,
  DialogoDeFaltantes,
} from './dialogos-venta';
import type { DatosDeAjuste } from './dialogos-venta';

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

/** Pregunta de descarte y los tres caminos de quien descarta (diseno-interfaz §9; IT-1057 e IT-1058). */
const confirmacion = () => capa().querySelector('[role="alertdialog"]');
async function enConfirmacion(texto: string): Promise<void> {
  boton(confirmacion() as HTMLElement, texto)!.click();
  await esperar();
}
const esc = () =>
  capa()
    .querySelector('.ui-dialogo')!
    .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
const equis = () =>
  (capa().querySelector('button[aria-label="Cerrar"]') as HTMLButtonElement).click();
const cancelar = () =>
  Array.from(capa().querySelectorAll('.acciones button'))
    .find((b) => b.textContent?.trim() === 'Cancelar')!
    .dispatchEvent(new MouseEvent('click', { bubbles: true }));

describe('IT-1057: Esc en «Descuento o precio a mano» con un ajuste escrito', () => {
  afterEach(() => limpiar());

  async function abrirAjuste(previo: Partial<DatosDeAjuste> = {}) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('ven.venta.crear'));
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(DialogoDeAjuste, {
      titulo: 'Descuento o precio a mano',
      datos: { nombre: 'Producto de prueba', puedeDescuento: true, puedePrecio: true, ...previo },
    });
    const cierres: unknown[] = [];
    ref.cerrado.subscribe((r) => cierres.push(r));
    await esperar();
    const descuento = () => campoPorEtiqueta(capa(), 'Descuento (%)')!;
    return { cierres, descuento };
  }

  it('con un descuento escrito, Esc, la X y «Cancelar» preguntan y «Cancelar» de la pregunta conserva el texto', async () => {
    const m = await abrirAjuste();
    escribir(m.descuento(), '15');
    await esperar();
    for (const camino of [esc, equis, cancelar]) {
      camino();
      await esperar();
      expect(confirmacion()?.textContent).toContain('Captura sin guardar');
      await enConfirmacion('Cancelar');
      expect(confirmacion()).toBeNull();
      expect(m.cierres).toEqual([]);
      expect(m.descuento().value).toBe('15');
    }
  });

  it('confirmar «Salir y descartar» cierra sin resultado', async () => {
    const m = await abrirAjuste();
    escribir(m.descuento(), '15');
    await esperar();
    cancelar();
    await esperar();
    await enConfirmacion('Salir y descartar');
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toEqual([undefined]);
  });

  it('abierto con un descuento previo y sin tocarlo, Esc cierra sin preguntar', async () => {
    const m = await abrirAjuste({ descuentoManual: 10 });
    expect(m.descuento().value).toBe('10');
    esc();
    await esperar();
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toEqual([undefined]);
  });

  it('cambiar solo el tipo también pregunta', async () => {
    const m = await abrirAjuste();
    boton(capa(), 'Precio')!.click();
    await esperar();
    expect(campoPorEtiqueta(capa(), 'Precio unitario')?.value).toBe('');
    esc();
    await esperar();
    expect(confirmacion()?.textContent).toContain('Captura sin guardar');
    expect(m.cierres).toEqual([]);
  });

  it('«Aplicar» cierra con el resultado sin preguntar', async () => {
    const m = await abrirAjuste({ descuentoManual: 10 });
    escribir(m.descuento(), '15');
    await esperar();
    (capa().querySelector('[data-aplicar-ajuste]') as HTMLButtonElement).click();
    await esperar();
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toEqual([{ descuentoManual: 15 }]);
  });
});

describe('IT-1058: Esc en «Productos sin existencia suficiente» con decisiones elegidas', () => {
  afterEach(() => limpiar());

  const linea = (id: string) => ({
    lineaId: id,
    conceptoId: `c-${id}`,
    nombre: `Producto ${id}`,
    solicitada: 3,
    disponible: 1,
  });

  async function abrirFaltantes(negativo: { negativoPermitido?: boolean } = {}) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('ven.venta.crear'));
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(DialogoDeFaltantes, {
      titulo: 'Productos sin existencia suficiente',
      datos: { lineas: [linea('l-1'), linea('l-2')], ...negativo },
      ancho: 'amplio',
    });
    const cierres: unknown[] = [];
    ref.cerrado.subscribe((r) => cierres.push(r));
    await esperar();
    const radio = (lineaId: string, valor: string) =>
      capa().querySelector(
        `[data-faltante="${lineaId}"] input[value="${valor}"]`,
      ) as HTMLInputElement;
    const elegir = async (lineaId: string, valor: string) => {
      radio(lineaId, valor).click();
      await esperar();
    };
    return { cierres, radio, elegir };
  }

  it('con una decisión, Esc, la X y «Cancelar» preguntan y «Cancelar» de la pregunta conserva la decisión', async () => {
    const m = await abrirFaltantes();
    await m.elegir('l-1', 'quitar');
    for (const camino of [esc, equis, cancelar]) {
      camino();
      await esperar();
      expect(confirmacion()?.textContent).toContain('Captura sin guardar');
      await enConfirmacion('Cancelar');
      expect(confirmacion()).toBeNull();
      expect(m.cierres).toEqual([]);
      expect(m.radio('l-1', 'quitar').checked).toBe(true);
    }
  });

  it('confirmar «Salir y descartar» cierra sin resultado', async () => {
    const m = await abrirFaltantes();
    await m.elegir('l-1', 'quitar');
    esc();
    await esperar();
    await enConfirmacion('Salir y descartar');
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toEqual([undefined]);
  });

  it('sin decisiones, Esc cierra sin preguntar', async () => {
    const m = await abrirFaltantes();
    esc();
    await esperar();
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toEqual([undefined]);
  });

  it('con todas elegidas, «Aplicar» cierra con las decisiones sin preguntar', async () => {
    const m = await abrirFaltantes({ negativoPermitido: true });
    await m.elegir('l-1', 'venderDisponible');
    await m.elegir('l-2', 'autorizarNegativo');
    (capa().querySelector('[data-aplicar-faltantes]') as HTMLButtonElement).click();
    await esperar();
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toEqual([{ 'l-1': 'venderDisponible', 'l-2': 'autorizarNegativo' }]);
  });

  it('IT-1445: cada producto dice en «usted» lo que pide y lo que hay', async () => {
    await abrirFaltantes();
    const leyenda = capa().querySelector('[data-faltante="l-1"] legend')?.textContent;
    expect(leyenda?.replace(/\s+/g, ' ').trim()).toBe('Producto l-1: pide 3, hay 1');
  });

  // IT-1244, AC-INV-06: la salida sin existencia solo se ofrece si el 422 lo dice.
  const DOS = ['Vender solo lo disponible', 'Quitar de la venta'];
  const TRES = [...DOS, 'Vender sin existencia (pide autorización)'];
  const opcionesDe = (lineaId: string) =>
    [...capa().querySelectorAll(`[data-faltante="${lineaId}"] label`)].map((l) =>
      l.textContent?.trim(),
    );

  for (const [caso, negativo, esperadas] of [
    ['apagado', { negativoPermitido: false }, DOS],
    ['sin el campo', {}, DOS],
    ['encendido', { negativoPermitido: true }, TRES],
  ] as const) {
    it(`AC-1244-2: parámetro ${caso}, cada producto ofrece ${esperadas.length} opciones`, async () => {
      const m = await abrirFaltantes(negativo);
      for (const lineaId of ['l-1', 'l-2']) expect(opcionesDe(lineaId)).toEqual(esperadas);
      expect(m.radio('l-1', 'autorizarNegativo') !== null).toBe(esperadas.length === 3);
    });

    it(`AC-1244-5: parámetro ${caso}, todo se alcanza y se aplica con el teclado`, async () => {
      const m = await abrirFaltantes(negativo);
      const radios = [...capa().querySelectorAll<HTMLInputElement>('input[type="radio"]')];
      expect(radios).toHaveLength(esperadas.length * 2);
      for (const radio of radios) {
        radio.focus();
        expect(document.activeElement).toBe(radio);
        expect(radio.tabIndex).toBeGreaterThanOrEqual(0);
      }
      // Controles nativos: Espacio marca el radio enfocado y Enter envía el formulario (equivalen a `click` en jsdom).
      const ultima = radios.at(-1) as HTMLInputElement;
      await m.elegir('l-1', 'quitar');
      ultima.focus();
      ultima.click();
      await esperar();
      const aplicar = capa().querySelector('[data-aplicar-faltantes]') as HTMLButtonElement;
      expect(aplicar.type).toBe('submit');
      aplicar.focus();
      expect(document.activeElement).toBe(aplicar);
      aplicar.click();
      await esperar();
      expect(m.cierres).toEqual([{ 'l-1': 'quitar', 'l-2': ultima.value }]);
    });
  }
});
