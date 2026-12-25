import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { Autorizaciones } from './autorizaciones';

const LISTA = `${API}/core/autorizaciones`;
const A1 = {
  id: 'au-1',
  accion: 'ven.descuento.autorizar',
  documentoTipo: 'venta',
  documentoId: 'v-1',
  valorSolicitado: 10,
  motivo: null,
  solicitante: { id: 'u-2', nombre: 'Beto Ruiz' },
  estado: 'pendiente',
  solicitadaEn: '2026-12-01T10:00:00-06:00',
  venceEn: '2026-12-01T10:15:00-06:00',
};
const pagina = (datos: object[], total = datos.length) => ({ datos, pagina: 1, tamano: 50, total });
const ficha = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const PUEDE = [{ permiso: 'ven.descuento.autorizar', limite: 20 }];

async function montar(permisos: { permiso: string; limite: unknown }[] = PUEDE) {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Autorizaciones);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
async function conLista() {
  const m = await montar();
  m.ctl.expectOne(`${LISTA}?estado=pendiente&pagina=1&tamano=50`).flush(pagina([A1]));
  await asentar(m.f);
  return m;
}

describe('Bandeja de autorizaciones (IT-020, alcance 2; SPEC-CORE-002 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('criterio 5: pide las pendientes con estado, pagina y tamano, y pinta la fila', async () => {
    const { el } = await conLista();
    expect(el.textContent).toContain('Beto Ruiz');
    expect(el.textContent).toContain('Descuento mayor al permitido');
    expect(el.querySelector('[data-resumen]')?.textContent).toContain(
      'Página 1 de 1 · 1 autorizaciones',
    );
  });

  it('precisión 4: la bandeja muestra el valor con su unidad', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${LISTA}?estado=pendiente&pagina=1&tamano=50`)
      .flush(pagina([{ ...A1, valorSolicitado: 1250, unidad: 'importe' }]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('$1,250.00');
  });

  const DESC = {
    descripcion: 'Vender bajo el costo: Balata delantera Ficticia',
    detalles: [
      { etiqueta: 'Producto', valor: 'Balata delantera Ficticia' },
      { etiqueta: 'Lista de precios', valor: 'Mostrador' },
      { etiqueta: 'Precio pedido', valor: '$90.00' },
    ],
  };

  it('H1: la bandeja y el detalle dicen qué se autoriza (descripción y detalles) y no muestran identificadores', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${LISTA}?estado=pendiente&pagina=1&tamano=50`)
      .flush(pagina([{ ...A1, ...DESC, motivoRequerido: false }]));
    await asentar(m.f);
    const tabla = m.el.textContent ?? '';
    expect(tabla).toContain('Vender bajo el costo: Balata delantera Ficticia');
    expect(tabla).toContain('Lista de precios: Mostrador');
    expect(tabla).toContain('Precio pedido: $90.00');
    expect(tabla).not.toContain('v-1');
    expect(tabla).not.toContain('ven.descuento.autorizar');
    boton(m.el, 'Abrir la solicitud de Beto')?.click();
    await asentar(m.f);
    const detalle = ficha().textContent ?? '';
    expect(detalle).toContain('Vender bajo el costo: Balata delantera Ficticia');
    expect(detalle).toContain('Lista de precios');
    expect(detalle).toContain('Mostrador');
    expect(detalle).not.toContain('v-1');
    expect(detalle).not.toContain('ven.descuento.autorizar');
  });

  it('H1: sin descripción ni detalles del servidor, un texto genérico y nunca el identificador', async () => {
    const { f, el } = await conLista();
    expect(el.textContent).not.toContain('v-1');
    boton(el, 'Abrir la solicitud de Beto')?.click();
    await asentar(f);
    expect(ficha().textContent).toContain('Descuento mayor al permitido');
    expect(ficha().textContent).not.toContain('v-1');
  });

  it('H1: con motivo obligatorio, aprobar sin motivo no envía nada y lo pide', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${LISTA}?estado=pendiente&pagina=1&tamano=50`)
      .flush(pagina([{ ...A1, ...DESC, motivoRequerido: true }]));
    await asentar(m.f);
    boton(m.el, 'Abrir la solicitud de Beto')?.click();
    await asentar(m.f);
    boton(ficha(), 'Aprobar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${LISTA}/au-1/aprobar`);
    expect(ficha().textContent).toContain('Escribe el motivo de la autorización.');
    escribir(campoPorEtiqueta(ficha(), 'Motivo'), 'Cliente frecuente');
    boton(ficha(), 'Aprobar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${LISTA}/au-1/aprobar`);
    expect(q.request.body).toEqual({ motivo: 'Cliente frecuente' });
    q.flush({ ...A1, estado: 'aprobada' });
  });

  it('H1: sin motivo obligatorio, aprobar sin motivo sigue mandando {}', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${LISTA}?estado=pendiente&pagina=1&tamano=50`)
      .flush(pagina([{ ...A1, motivoRequerido: false }]));
    await asentar(m.f);
    boton(m.el, 'Abrir la solicitud de Beto')?.click();
    await asentar(m.f);
    boton(ficha(), 'Aprobar')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${LISTA}/au-1/aprobar`).request.body).toEqual({});
  });

  it('H1: el 422 motivo_requerido del servidor se dice en palabras', async () => {
    const { f, ctl, el } = await conLista();
    boton(el, 'Abrir la solicitud de Beto')?.click();
    await asentar(f);
    boton(ficha(), 'Aprobar')?.click();
    await asentar(f);
    ctl
      .expectOne(`${LISTA}/au-1/aprobar`)
      .flush({ codigo: 'core.autorizacion.motivo_requerido' }, { status: 422, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('Escribe el motivo');
  });

  it('el filtro de estado vuelve a pedir ?estado= y regresa a la página 1', async () => {
    const { f, ctl, el } = await conLista();
    componenteDe<{ cambiarEstado(e: string): void }>(el).cambiarEstado('aprobada');
    await asentar(f);
    ctl.expectOne(`${LISTA}?estado=aprobada&pagina=1&tamano=50`).flush(pagina([]));
  });

  it('diseño 2026-12: el combo de estado tiene «Todos», que pide sin ?estado= (el servidor trae todas)', async () => {
    const { f, ctl, el } = await conLista();
    const c = componenteDe<{
      cambiarEstado(e: string): void;
      opcionesEstado: { valor: string; etiqueta: string }[];
    }>(el);
    expect(c.opcionesEstado[0]).toEqual({ valor: 'todos', etiqueta: 'Todos' });
    c.cambiarEstado('todos');
    await asentar(f);
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([]));
    c.cambiarEstado('pendiente');
    await asentar(f);
    ctl.expectOne(`${LISTA}?estado=pendiente&pagina=1&tamano=50`).flush(pagina([]));
  });

  it('sin permiso de autorizar de ningún módulo no pide nada y lo dice', async () => {
    const { f, ctl, el } = await montar([{ permiso: 'core.rol.administrar', limite: null }]);
    await asentar(f);
    ctl.expectNone((r) => r.url.startsWith(LISTA));
    expect(el.textContent).toContain('No tienes permiso para resolver autorizaciones');
  });

  it('aprobar con la sesión propia: POST /aprobar con Idempotency-Key y sin credenciales', async () => {
    const { f, ctl, el } = await conLista();
    boton(el, 'Abrir la solicitud de Beto')?.click();
    await asentar(f);
    boton(ficha(), 'Aprobar')?.click();
    await asentar(f);
    const q = ctl.expectOne(`${LISTA}/au-1/aprobar`);
    expect(q.request.body).toEqual({});
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      ...A1,
      estado: 'aprobada',
      resueltaEn: '2026-12-01T10:05:00-06:00',
      autorizador: { id: 'u-1', nombre: 'Ana' },
      autoautorizada: false,
    });
    await asentar(f);
    expect(ficha().textContent).toContain('Aprobada');
    expect(boton(ficha(), 'Rechazar')).toBeNull();
  });

  it('rechazar exige motivo; con motivo manda { motivo }', async () => {
    const { f, ctl, el } = await conLista();
    boton(el, 'Abrir la solicitud de Beto')?.click();
    await asentar(f);
    boton(ficha(), 'Rechazar')?.click();
    await asentar(f);
    ctl.expectNone(`${LISTA}/au-1/rechazar`);
    expect(ficha().textContent).toContain('Escribe el motivo del rechazo.');
    escribir(campoPorEtiqueta(ficha(), 'Motivo'), 'Fuera de política');
    boton(ficha(), 'Rechazar')?.click();
    await asentar(f);
    const q = ctl.expectOne(`${LISTA}/au-1/rechazar`);
    expect(q.request.body).toEqual({ motivo: 'Fuera de política' });
    q.flush({ ...A1, estado: 'rechazada' });
    await asentar(f);
    expect(ficha().textContent).toContain('Rechazada');
  });

  it('409 transicion_invalida: dice que ya se resolvió y «Actualizar» vuelve a leer la solicitud', async () => {
    const { f, ctl, el } = await conLista();
    boton(el, 'Abrir la solicitud de Beto')?.click();
    await asentar(f);
    boton(ficha(), 'Aprobar')?.click();
    await asentar(f);
    ctl
      .expectOne(`${LISTA}/au-1/aprobar`)
      .flush({ codigo: 'core.autorizacion.transicion_invalida' }, { status: 409, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('ya fue resuelta');
    boton(ficha(), 'Actualizar')?.click();
    await asentar(f);
    ctl.expectOne(`${LISTA}/au-1`).flush({ ...A1, estado: 'usada' });
    await asentar(f);
    expect(ficha().textContent).toContain('Usada');
  });

  it('422 limite_insuficiente al aprobar con la sesión propia se muestra', async () => {
    const { f, ctl, el } = await conLista();
    boton(el, 'Abrir la solicitud de Beto')?.click();
    await asentar(f);
    boton(ficha(), 'Aprobar')?.click();
    await asentar(f);
    ctl
      .expectOne(`${LISTA}/au-1/aprobar`)
      .flush({ codigo: 'core.autorizacion.limite_insuficiente' }, { status: 422, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('límite');
  });

  it('criterio 7: axe sin violaciones en la lista y en el detalle', async () => {
    const { f, el } = await conLista();
    expect(await violacionesAxe(el)).toEqual([]);
    boton(el, 'Abrir la solicitud de Beto')?.click();
    await asentar(f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
