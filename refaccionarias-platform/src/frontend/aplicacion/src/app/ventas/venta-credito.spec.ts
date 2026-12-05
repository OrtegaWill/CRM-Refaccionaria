import { TestBed } from '@angular/core/testing';
import { PRESENTADOR_DE_AUTORIZACION } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, capa, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  PERMISOS_DE_VENTA,
  POS,
  TURNO_ABIERTO,
  VEN,
  configurarVen,
  pulsar,
  responderCalculos,
  responderFormas,
} from '../../pruebas/ven';
import { VentaMostrador } from './venta-mostrador';

const FIN = '/api/v1/fin';
const CON_FIN = { banderas: { venPos: true, core002: true, fin: true } };
const SIN_FIN = { banderas: { venPos: true, core002: true } };
const CON_LINEA = [...PERMISOS_DE_VENTA, 'fin.credito.administrar'];
const CLIENTE = { id: 'cli-1', nombre: 'Transportes Ficticios SA' };

const linea = (disponible: number) => ({
  terceroId: CLIENTE.id,
  tercero: { id: CLIENTE.id, nombre: CLIENTE.nombre },
  limite: 5000,
  diasPlazo: 30,
  estado: 'activa',
  saldo: 5000 - disponible,
  disponible,
  excedido: false,
  vencido: { bloqueado: false, importe: 0 },
  version: 1,
  actualizadoEn: '2026-12-03T10:00:00Z',
});

async function montar(
  p: string[] = CON_LINEA,
  banderas: { banderas: Record<string, boolean> } = CON_FIN,
  proveedores: Parameters<typeof configurarVen>[0] = [],
) {
  const ctl = configurarVen(proveedores, banderas);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  if (p.includes('pos.cobro.registrar')) ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;

async function conProducto(m: M): Promise<void> {
  const campo = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
  escribir(campo, 'COD-001');
  pulsar('Enter', campo);
  await asentar(m.f);
  responderCalculos(m.ctl);
  await asentar(m.f);
}

/** Elige al cliente del ticket y responde su línea (`null`: 404 sin línea; `undefined`: no se espera la consulta). */
async function conCliente(m: M, respuesta?: ReturnType<typeof linea> | null): Promise<void> {
  (
    m.f.componentInstance as unknown as { carrito: { fijarCliente(c: unknown): void } }
  ).carrito.fijarCliente(CLIENTE);
  await asentar(m.f);
  responderCalculos(m.ctl);
  if (respuesta !== undefined) {
    const q = m.ctl.expectOne(`${FIN}/creditos/${CLIENTE.id}`);
    if (respuesta) q.flush(respuesta);
    else q.flush({ codigo: 'fin.credito.sin_linea' }, { status: 404, statusText: 'x' });
  }
  await asentar(m.f);
}

const botonCredito = (m: M) => m.el.querySelector('[data-a-credito]') as HTMLButtonElement | null;
const RESPUESTA = {
  id: 'doc-c',
  folio: 'A-000700',
  estado: 'confirmado',
  moneda: 'MXN',
  preciosConImpuesto: false,
  subtotal: 100,
  descuentoTotal: 0,
  impuestos: 16,
  total: 116,
  aCredito: true,
  importeACredito: 116,
  importePagado: 0,
  cambio: 0,
  saldoPorPagar: 0,
  lineas: [],
  version: 1,
};

describe('Venta a crédito en pantalla (IT-049; SPEC-VEN-001 §5.1 y §6.1, SPEC-FIN-001 §5.1)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('sin la bandera fin no aparece nada: ni sección, ni botón, ni atajo Alt+C, ni consulta de la línea', async () => {
    const m = await montar(CON_LINEA, SIN_FIN);
    await conProducto(m);
    await conCliente(m);
    expect(m.el.querySelector('[data-credito-venta]')).toBeNull();
    expect(botonCredito(m)).toBeNull();
    pulsar('c', document, { altKey: true });
    await asentar(m.f);
    m.ctl.expectNone(`${VEN}/documentos`);
    m.ctl.expectNone(`${FIN}/creditos/${CLIENTE.id}`);
  });

  it('BR-VEN-001: público en general no puede vender a crédito: el botón está apagado, se explica y nada sale', async () => {
    const m = await montar();
    await conProducto(m);
    expect(botonCredito(m)?.disabled).toBe(true);
    expect(m.el.querySelector('[data-credito-publico]')?.textContent).toContain('elige un cliente');
    pulsar('c', document, { altKey: true });
    await asentar(m.f);
    m.ctl.expectNone(`${VEN}/documentos`);
  });

  it('con cliente y línea muestra límite, saldo y disponible del servidor; vender envía aCredito sin pagos y no abre el cobro', async () => {
    const m = await montar();
    await conProducto(m);
    await conCliente(m, linea(4000));
    expect(m.el.querySelector('[data-linea-credito]')?.textContent).toContain('$5,000.00');
    expect(m.el.querySelector('[data-credito-disponible]')?.textContent).toContain('$4,000.00');
    expect(m.el.querySelector('[data-credito-excede]')).toBeNull();
    botonCredito(m)!.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${VEN}/documentos`);
    expect(q.request.body.aCredito).toBe(true);
    expect(q.request.body.clienteId).toBe(CLIENTE.id);
    expect(q.request.body.totalEsperado).toBe(116);
    expect(q.request.body.pagos).toBeUndefined();
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(document.querySelector('app-cobro-dialogo')).toBeNull();
    q.flush(RESPUESTA);
    await asentar(m.f);
    expect(m.el.querySelector('[data-ultima-venta]')?.textContent).toContain('Venta a crédito');
    expect(m.el.querySelector('[data-ultima-venta]')?.textContent).toContain('A-000700');
    expect(m.el.querySelector('[data-ticket-vacio]')).not.toBeNull();
  });

  it('el atajo Alt+C vende a crédito igual que el botón', async () => {
    const m = await montar();
    await conProducto(m);
    await conCliente(m, linea(4000));
    pulsar('c', document, { altKey: true });
    await asentar(m.f);
    expect(m.ctl.expectOne(`${VEN}/documentos`).request.body.aCredito).toBe(true);
  });

  it('sin línea: lo dice y no deja vender a crédito (FIN: fin.credito.sin_linea)', async () => {
    const m = await montar();
    await conProducto(m);
    await conCliente(m, null);
    expect(m.el.querySelector('[data-credito-sin-linea]')?.textContent).toContain(
      'no tiene crédito asignado',
    );
    expect(botonCredito(m)?.disabled).toBe(true);
    m.ctl.expectNone(`${VEN}/documentos`);
  });

  it('sin permiso de ver la línea no se muestra ni se consulta; el servidor decide y su 422 se explica en palabras', async () => {
    const m = await montar(PERMISOS_DE_VENTA);
    await conProducto(m);
    await conCliente(m);
    expect(m.el.querySelector('[data-linea-credito]')).toBeNull();
    m.ctl.expectNone(`${FIN}/creditos/${CLIENTE.id}`);
    botonCredito(m)!.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${VEN}/documentos`)
      .flush({ codigo: 'fin.credito.sin_linea' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'no tiene crédito asignado',
    );
    expect(m.el.querySelector('[data-ticket-vacio]')).toBeNull();
    // Un error no deja la venta marcada a crédito: el cobro normal sigue siendo de contado.
    expect(botonCredito(m)?.disabled).toBe(false);
  });

  it('excedida: avisa que otra persona debe autorizar; el 428 se atiende con la autorización y se reenvía con la MISMA clave', async () => {
    const m = await montar(CON_LINEA, CON_FIN, [
      {
        provide: PRESENTADOR_DE_AUTORIZACION,
        useValue: {
          abrirDialogo: async () => ({ decision: 'autorizada' as const, autorizacionId: 'aut-1' }),
          ofrecerVolverAPedir: async () => false,
        },
      },
    ]);
    await conProducto(m);
    await conCliente(m, linea(50));
    expect(m.el.querySelector('[data-credito-excede]')?.textContent).toContain(
      'autorización de otra persona',
    );
    botonCredito(m)!.click();
    await asentar(m.f);
    const primera = m.ctl.expectOne(`${VEN}/documentos`);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.flush(
      {
        tipo: 'requiere-autorizacion',
        solicitudId: 'sol-1',
        accion: 'fin.credito.autorizar_excedente',
        motivoRequerido: true,
        valorSolicitado: 116,
        limiteUsuario: 50,
      },
      { status: 428, statusText: 'Precondition Required' },
    );
    await asentar(m.f);
    await new Promise((r) => setTimeout(r, 0));
    await asentar(m.f);
    const segunda = m.ctl.expectOne(`${VEN}/documentos`);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segunda.request.body.autorizacionId).toBe('aut-1');
    segunda.flush(RESPUESTA);
    await asentar(m.f);
    expect(m.el.querySelector('[data-ultima-venta]')?.textContent).toContain('A-000700');
  });

  it('clave repetida: con la respuesta perdida, reintentar manda el MISMO cuerpo (aCredito) y la MISMA clave', async () => {
    const m = await montar();
    await conProducto(m);
    await conCliente(m, linea(4000));
    botonCredito(m)!.click();
    await asentar(m.f);
    const original = m.ctl.expectOne(`${VEN}/documentos`);
    original.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    (m.el.querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const otra = m.ctl.expectOne(`${VEN}/documentos`);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(
      original.request.headers.get('Idempotency-Key'),
    );
    expect(otra.request.body).toEqual(original.request.body);
    expect(otra.request.body.aCredito).toBe(true);
    otra.flush(RESPUESTA);
    await asentar(m.f);
    expect(m.el.querySelector('[data-ultima-venta]')?.textContent).toContain('Venta a crédito');
  });
});

const ACCION_EXCEDENTE = 'fin.credito.autorizar_excedente';
const requiere = (accion: string) => ({
  tipo: 'requiere-autorizacion',
  solicitudId: 'sol-9',
  accion,
  motivoRequerido: true,
  valorSolicitado: 116,
  limiteUsuario: 500,
});
const SIN_AUTORIZAR = [
  {
    provide: PRESENTADOR_DE_AUTORIZACION,
    useValue: {
      abrirDialogo: async () => ({ decision: 'cancelada' as const }),
      ofrecerVolverAPedir: async () => false,
    },
  },
];

/** AC-FIN-01: límite 10,000.00 y saldo 9,500.00; la venta a crédito se detiene y nadie autoriza ahí mismo. */
async function detenida(p: string[] = CON_LINEA, accion = ACCION_EXCEDENTE) {
  const m = await montar(p, CON_FIN, SIN_AUTORIZAR);
  await conProducto(m);
  await conCliente(m, { ...linea(500), limite: 10000, saldo: 9500 });
  botonCredito(m)!.click();
  await asentar(m.f);
  const q = m.ctl.expectOne(`${VEN}/documentos`);
  q.flush(requiere(accion), { status: 428, statusText: 'Precondition Required' });
  await responderTras428(m);
  return { m, q };
}

async function responderTras428(m: M): Promise<void> {
  await asentar(m.f);
  await new Promise((r) => setTimeout(r, 0));
  await asentar(m.f);
}

const oferta = (m: M) => m.el.querySelector('[data-credito-detenido]');
const pulsarBoton = async (m: M, selector: string) => {
  (m.el.querySelector(selector) as HTMLButtonElement).click();
  await asentar(m.f);
};

describe('Foco tras vender a crédito (IT-243 A2, diseño §7)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('registrada la venta a crédito, el foco vuelve a la búsqueda', async () => {
    const m = await montar();
    await conProducto(m);
    await conCliente(m, linea(500));
    botonCredito(m)!.focus();
    botonCredito(m)!.click();
    await asentar(m.f);
    m.ctl.expectOne(`${VEN}/documentos`).flush(RESPUESTA);
    await asentar(m.f);
    expect(document.activeElement).toBe(m.el.querySelector('ui-busqueda input'));
    m.ctl.match(() => true);
  });
});

describe('Venta a crédito detenida: pedir autorización o pagar de contado (IT-236; AC-FIN-01, BR-FIN-002)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('AC-FIN-01: al detenerse ofrece las dos salidas, no registra nada y conserva el ticket', async () => {
    const { m } = await detenida();
    expect(oferta(m)?.textContent).toContain('La venta a crédito se detuvo');
    expect(oferta(m)?.querySelector('[data-pedir-autorizacion]')?.textContent).toContain(
      'Pedir autorización',
    );
    expect(oferta(m)?.querySelector('[data-pagar-contado]')?.textContent).toContain(
      'Cobrar de contado',
    );
    expect(m.el.querySelector('[data-error-accion]')).toBeNull();
    expect(m.el.querySelector('[data-ticket-vacio]')).toBeNull();
    m.ctl.expectNone(`${POS}/ventas`);
    m.ctl.expectNone(`${VEN}/documentos`);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  for (const via of ['botón', 'F9'] as const)
    it(`AC-FIN-01: cobrar de contado (${via}) envía la misma venta sin condición de crédito, con clave nueva y sin el rechazo anterior`, async () => {
      const { m, q } = await detenida();
      if (via === 'botón') await pulsarBoton(m, '[data-pagar-contado]');
      else {
        pulsar('F9');
        await asentar(m.f);
      }
      responderFormas(m.ctl);
      await asentar(m.f);
      expect(capa().querySelector('app-cobro-dialogo')).not.toBeNull();
      expect(capa().querySelector('[data-error-cobro]')).toBeNull();
      expect(oferta(m)).toBeNull();
      (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
      await asentar(m.f);
      const contado = m.ctl.expectOne(`${POS}/ventas`);
      expect(contado.request.body.aCredito).toBe(false);
      expect(contado.request.body.documentoId).toBe(q.request.body.documentoId);
      expect(contado.request.body.clienteId).toBe(CLIENTE.id);
      expect(contado.request.body.autorizacionId).toBeUndefined();
      expect(contado.request.body.pagos).toEqual([
        { pagoId: expect.any(String), formaPagoId: 'EFE', importe: 116 },
      ]);
      expect(contado.request.headers.get('Idempotency-Key')).not.toBe(
        q.request.headers.get('Idempotency-Key'),
      );
    });

  it('AC-FIN-01: pedir autorización vuelve a enviar la venta a crédito del mismo documento', async () => {
    const { m, q } = await detenida();
    await pulsarBoton(m, '[data-pedir-autorizacion]');
    const otra = m.ctl.expectOne(`${VEN}/documentos`);
    expect(otra.request.body.aCredito).toBe(true);
    expect(otra.request.body.documentoId).toBe(q.request.body.documentoId);
    otra.flush(RESPUESTA);
    await asentar(m.f);
    expect(oferta(m)).toBeNull();
    expect(m.el.querySelector('[data-ultima-venta]')?.textContent).toContain('Venta a crédito');
  });

  it('AC-FIN-01: sin permiso de cobrar, el contado se ofrece dejando el documento pendiente de cobro', async () => {
    const { m } = await detenida(['ven.venta.crear', 'fin.credito.administrar']);
    expect(oferta(m)?.querySelector('[data-pagar-contado]')).toBeNull();
    await pulsarBoton(m, '[data-contado-pendiente]');
    const q = m.ctl.expectOne(`${VEN}/documentos`);
    expect(q.request.body.aCredito).toBe(false);
  });

  it('AC-FIN-01: si la respuesta se perdió y el reintento se detiene por el límite, también se ofrece', async () => {
    const m = await montar(CON_LINEA, CON_FIN, SIN_AUTORIZAR);
    await conProducto(m);
    await conCliente(m, linea(500));
    botonCredito(m)!.click();
    await asentar(m.f);
    m.ctl.expectOne(`${VEN}/documentos`).error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(oferta(m)).toBeNull();
    await pulsarBoton(m, '[data-reintentar]');
    m.ctl
      .expectOne(`${VEN}/documentos`)
      .flush(requiere(ACCION_EXCEDENTE), { status: 428, statusText: 'x' });
    await responderTras428(m);
    expect(oferta(m)).not.toBeNull();
  });

  it('otra autorización (descuento) detenida en una venta a crédito no se presenta como límite excedido', async () => {
    const { m } = await detenida(CON_LINEA, 'ven.descuento.autorizar');
    expect(oferta(m)).toBeNull();
    expect(m.el.querySelector('[data-error-accion]')).not.toBeNull();
  });

  it('la oferta es de ese ticket y ese cliente: con otro cliente desaparece', async () => {
    const { m } = await detenida();
    (
      m.f.componentInstance as unknown as { carrito: { fijarCliente(c: unknown): void } }
    ).carrito.fijarCliente(null);
    await asentar(m.f);
    expect(oferta(m)).toBeNull();
  });
});
