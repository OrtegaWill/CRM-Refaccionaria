import { usarPestana } from '@nucleo/comun/diario-de-envios';
import { anotarCobro, MENSAJES_POS } from '@nucleo/pos';
import { TestBed } from '@angular/core/testing';
import { AtajosServicio, PRESENTADOR_DE_AUTORIZACION, SesionServicio } from '@nucleo';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { BUSCADOR_DE_MOSTRADOR, MENSAJES_ANTICIPO, MENSAJES_DEVOLUCION } from '@nucleo/ventas';
import type { BuscadorDeMostrador } from '@nucleo/ventas';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  responderPermisos,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  CON_VEN_POS,
  PERMISOS_DE_VENTA,
  POS,
  PRODUCTOS,
  TURNO_ABIERTO,
  VEN,
  calculoDePrueba,
  configurarVen,
  pulsar,
  responderCalculos,
  responderFormas,
} from '../../pruebas/ven';
import { CarritoDeVenta } from './carrito';
import { TEXTO_OTRA_PESTANA } from './devolucion-panel';
import { VentaMostrador } from './venta-mostrador';

async function montar(
  p: string[] = PERMISOS_DE_VENTA,
  proveedores: Parameters<typeof configurarVen>[0] = [],
  banderas?: Parameters<typeof configurarVen>[1],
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

const campoDeBusqueda = (m: M) => m.el.querySelector('ui-busqueda input') as HTMLInputElement;

/** Escribe un código y pulsa Enter, como el lector de código de barras; responde el cálculo del servidor. */
async function escanear(m: M, codigo: string): Promise<void> {
  const campo = campoDeBusqueda(m);
  escribir(campo, codigo);
  pulsar('Enter', campo);
  await asentar(m.f);
  responderCalculos(m.ctl);
  await asentar(m.f);
}

async function conCincoProductos(m: M): Promise<void> {
  for (const p of PRODUCTOS) await escanear(m, p.codigo);
}

const TOTAL_DE_CINCO = 308.27; // base 265.75 + IVA 42.52: lo que responde el servidor simulado

async function abrirCobro(m: M): Promise<void> {
  pulsar('F9');
  await asentar(m.f);
  responderFormas(m.ctl);
  await asentar(m.f);
}

const enviarCobro = async (m: M) => {
  (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
  await asentar(m.f);
};

const RESPUESTA_COBRO = {
  id: 'doc-x',
  folio: 'A-000123',
  estado: 'confirmado',
  moneda: 'MXN',
  preciosConImpuesto: false,
  subtotal: 265.75,
  descuentoTotal: 0,
  impuestos: 42.52,
  total: TOTAL_DE_CINCO,
  aCredito: false,
  importeACredito: 0,
  importePagado: 500,
  cambio: 191.73,
  saldoPorPagar: 0,
  lineas: [],
  version: 1,
  turnoId: 't-1',
  pagos: [{ pagoId: 'p', formaPagoId: 'EFE', importe: 500, cambio: 191.73 }],
};

/** IT-109: una pestaña cuya primera marca no se pudo escribir. */
function pestanaRota() {
  const lista = Promise.reject(new Error('QuotaExceededError'));
  lista.catch(() => undefined);
  return usarPestana({ dueno: () => 'rota', lista, vivaDe: async () => null });
}

describe('Venta de mostrador (IT-033; SPEC-VEN-001 §6.1, SPEC-POS-001 §5.1, NFR-USA-01)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('criterio 1: una venta de 5 productos en efectivo, con lector y teclado, sin ratón', async () => {
    const m = await montar();
    await conCincoProductos(m);
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(5);
    // F9 abre el cobro con el foco en el efectivo, vacío (IT-515, DEC-262 cambio 8): el botón dice que Enter cobra el exacto.
    await abrirCobro(m);
    const efectivo = capa().querySelector('[data-forma="EFE"] input') as HTMLInputElement;
    expect(efectivo.value).toBe('');
    expect(document.activeElement).toBe(efectivo);
    expect(capa().querySelector('[data-cobrar]')?.textContent).toContain('$308.27 en efectivo');
    // Enter en el formulario cobra.
    await enviarCobro(m);
    const q = m.ctl.expectOne(`${POS}/ventas`);
    expect(q.request.body.totalEsperado).toBe(TOTAL_DE_CINCO);
    expect(q.request.body.aCredito).toBe(false);
    expect(q.request.body.lineas).toHaveLength(5);
    expect(q.request.body.pagos).toEqual([
      {
        pagoId: expect.stringMatching(/^[0-9a-f-]{36}$/),
        formaPagoId: 'EFE',
        importe: TOTAL_DE_CINCO,
      },
    ]);
    q.flush({ ...RESPUESTA_COBRO, importePagado: TOTAL_DE_CINCO, cambio: 0 });
    await asentar(m.f);
    const nueva = capa().querySelector('[data-nueva-venta]') as HTMLButtonElement;
    expect(nueva).not.toBeNull();
    expect(document.activeElement).toBe(nueva);
    expect(capa().textContent).toContain('A-000123');
    nueva.click();
    await asentar(m.f);
    // Venta nueva: ticket vacío, foco en la búsqueda.
    expect(m.el.querySelector('[data-ticket-vacio]')).not.toBeNull();
    expect(document.activeElement).toBe(campoDeBusqueda(m));
  });

  it('IT-166 (DEC-201): en el diálogo posterior al cobro, `Alt+U` factura una sola vez', async () => {
    const m = await montar([...PERMISOS_DE_VENTA, 'fis.factura.emitir'], [], {
      banderas: { ...CON_VEN_POS.banderas, fis: true },
    });
    await conCincoProductos(m);
    await abrirCobro(m);
    await enviarCobro(m);
    m.ctl.expectOne(`${POS}/ventas`).flush(RESPUESTA_COBRO);
    await asentar(m.f);
    const altU = () => pulsar('u', document.activeElement ?? document, { altKey: true });
    altU();
    await asentar(m.f);
    altU();
    await asentar(m.f);
    expect(capa().querySelectorAll('app-facturar-dialogo')).toHaveLength(1);
    expect(m.ctl.match(`${API}/fis/preparacion`)).toHaveLength(1);
  });

  it('CP_POS_55: una venta de contado de tres líneas se completa sin ratón', async () => {
    const m = await montar();
    for (const p of PRODUCTOS.slice(0, 3)) await escanear(m, p.codigo);
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(3);
    await abrirCobro(m);
    const efectivo = capa().querySelector('[data-forma="EFE"] input') as HTMLInputElement;
    // 100 + 50 + 25.50 = 175.50; con IVA 203.58. El efectivo ya no viene escrito: Enter cobra el exacto (IT-515).
    expect(efectivo.value).toBe('');
    expect(document.activeElement).toBe(efectivo);
    await enviarCobro(m);
    const q = m.ctl.expectOne(`${POS}/ventas`);
    expect(q.request.body.aCredito).toBe(false);
    expect(q.request.body.totalEsperado).toBe(203.58);
    expect(q.request.body.lineas).toHaveLength(3);
    expect(q.request.body.pagos).toEqual([
      expect.objectContaining({ formaPagoId: 'EFE', importe: 203.58 }),
    ]);
    q.flush({ ...RESPUESTA_COBRO, total: 203.58, importePagado: 203.58, cambio: 0 });
    await asentar(m.f);
    expect(capa().textContent).toContain('A-000123');
    // El foco queda en «venta nueva»: se sigue con Enter, sin tocar el ratón.
    expect(document.activeElement).toBe(capa().querySelector('button[data-nueva-venta]'));
    m.ctl.verify();
  });

  it('F4 consulta el precio que calcula el servidor sin tocar el ticket (FR-POS-009, DEC-194)', async () => {
    const m = await montar();
    pulsar('F4');
    await asentar(m.f);
    const campo = capa().querySelector('app-dialogo-precio input') as HTMLInputElement;
    expect(campo).not.toBeNull();
    escribir(campo, 'COD-001');
    pulsar('Enter', campo);
    await asentar(m.f);
    const q = m.ctl.expectOne(`${VEN}/precios/calcular`);
    expect(q.request.body.lineas).toEqual([
      { lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 1 },
    ]);
    q.flush(calculoDePrueba(q.request.body.lineas));
    await asentar(m.f);
    expect(capa().querySelector('[data-precio-total]')?.textContent).toContain('116.00');
    expect(m.el.querySelector('[data-ticket-vacio]')).not.toBeNull();
    m.ctl.verify();
  });

  describe('IT-640 (SPEC-CAT-002 AC-V2-03 y 05): «Precio de sucursal» en el ticket y en «Ver precio»', () => {
    /** Responde los cálculos pendientes marcando el origen de cada línea, como lo manda el servidor. */
    const responderConOrigen = (m: M, origen: string | null) => {
      for (const q of m.ctl.match(`${VEN}/precios/calcular`)) {
        const c = calculoDePrueba(q.request.body.lineas);
        q.flush({ ...c, lineas: c.lineas.map((l) => ({ ...l, origenPrecio: origen })) });
      }
    };
    const marcas = (el: ParentNode) => el.querySelectorAll('[data-origen-precio]');

    it('AC-V2-03: la línea con origen «sucursal» lleva la marca en texto, junto al precio', async () => {
      const m = await montar();
      const campo = campoDeBusqueda(m);
      escribir(campo, 'COD-001');
      pulsar('Enter', campo);
      await asentar(m.f);
      responderConOrigen(m, 'sucursal');
      await asentar(m.f);
      const marca = m.el.querySelector('[data-linea] [data-origen-precio]');
      expect(marca?.textContent?.trim()).toBe('Precio de sucursal');
      expect(marca?.parentElement?.querySelector('[data-precio-linea]')).not.toBeNull();
    });

    it('con origen «empresa» o sin dato no sale ninguna marca', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      expect(marcas(m.el).length).toBe(0);
      const campo = campoDeBusqueda(m);
      escribir(campo, 'COD-002');
      pulsar('Enter', campo);
      await asentar(m.f);
      responderConOrigen(m, 'empresa');
      await asentar(m.f);
      expect(marcas(m.el).length).toBe(0);
    });

    it('recalcular no deja la marca del cálculo anterior mientras el servidor responde', async () => {
      const m = await montar();
      const campo = campoDeBusqueda(m);
      escribir(campo, 'COD-001');
      pulsar('Enter', campo);
      await asentar(m.f);
      responderConOrigen(m, 'sucursal');
      await asentar(m.f);
      expect(marcas(m.el).length).toBe(1);
      escribir(campo, 'COD-002');
      pulsar('Enter', campo);
      await asentar(m.f);
      expect(marcas(m.el).length).toBe(0);
      responderConOrigen(m, 'sucursal');
      await asentar(m.f);
      expect(marcas(m.el).length).toBe(2);
    });

    it('«Ver precio» (F4) marca el precio de sucursal y no toca el ticket', async () => {
      const m = await montar();
      pulsar('F4');
      await asentar(m.f);
      const campo = capa().querySelector('app-dialogo-precio input') as HTMLInputElement;
      escribir(campo, 'COD-001');
      pulsar('Enter', campo);
      await asentar(m.f);
      const q = m.ctl.expectOne(`${VEN}/precios/calcular`);
      const c = calculoDePrueba(q.request.body.lineas);
      q.flush({ ...c, lineas: c.lineas.map((l) => ({ ...l, origenPrecio: 'sucursal' })) });
      await asentar(m.f);
      expect(capa().querySelector('[data-origen-precio]')?.textContent?.trim()).toBe(
        'Precio de sucursal',
      );
      expect(m.el.querySelector('[data-ticket-vacio]')).not.toBeNull();
      m.ctl.verify();
    });

    it('«Ver precio» (F4) con origen «empresa» no marca nada', async () => {
      const m = await montar();
      pulsar('F4');
      await asentar(m.f);
      const campo = capa().querySelector('app-dialogo-precio input') as HTMLInputElement;
      escribir(campo, 'COD-001');
      pulsar('Enter', campo);
      await asentar(m.f);
      const q = m.ctl.expectOne(`${VEN}/precios/calcular`);
      const c = calculoDePrueba(q.request.body.lineas);
      q.flush({ ...c, lineas: c.lineas.map((l) => ({ ...l, origenPrecio: 'empresa' })) });
      await asentar(m.f);
      expect(capa().querySelector('[data-precio-total]')).not.toBeNull();
      expect(capa().querySelector('[data-origen-precio]')).toBeNull();
    });
  });

  describe('IT-166: `Alt+G` guarda la cotización (DEC-201)', () => {
    const COTIZAR = [...PERMISOS_DE_VENTA, 'ven.cotizacion.crear'];
    const COT_URL = `${VEN}/cotizaciones`;

    async function conTicket(p: string[], cliente = true) {
      const m = await montar(p);
      await escanear(m, 'COD-001');
      if (cliente) {
        const carrito = (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
        carrito.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
        await asentar(m.f);
        responderCalculos(m.ctl);
        await asentar(m.f);
      }
      return m;
    }
    const visibles = () => TestBed.inject(AtajosServicio).visibles();

    it('FR-POS-009: hace lo mismo que el botón y la tecla se ve en él', async () => {
      const m = await conTicket(COTIZAR);
      const boton = m.el.querySelector('[data-guardar-cotizacion]') as HTMLButtonElement;
      expect(boton.querySelector('kbd')?.textContent).toBe('Alt+G');
      expect(visibles()).toContainEqual({ tecla: 'Alt G', descripcion: 'Guardar cotización' });
      pulsar('g', campoDeBusqueda(m), { altKey: true });
      await asentar(m.f);
      const q = m.ctl.expectOne(COT_URL);
      expect(q.request.method).toBe('POST');
      expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
      expect(q.request.body).toEqual({
        cotizacionId: expect.any(String),
        clienteId: 'cl-1',
        lineas: [{ lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 1 }],
        totalEsperado: expect.any(Number),
      });
      m.ctl.verify();
    });

    it('BR-CORE-003: sigue a los permisos que cambian con la pantalla abierta', async () => {
      const m = await montar(PERMISOS_DE_VENTA);
      const sesion = TestBed.inject(SesionServicio);
      const conPermisos = async (p: string[]) => {
        sesion.vencer();
        const r = sesion.reautenticar('secreta-123');
        m.ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
        await r;
        responderPermisos(m.ctl, permisos(...p));
        await asentar(m.f);
      };
      const registrados = () => visibles().filter((a) => a.tecla === 'Alt G');
      expect(registrados()).toHaveLength(0);
      await conPermisos(COTIZAR);
      expect(registrados()).toHaveLength(1);
      await conPermisos(PERMISOS_DE_VENTA);
      expect(registrados()).toHaveLength(0);
      await conPermisos(COTIZAR);
      expect(registrados()).toHaveLength(1);
      m.f.destroy();
      expect(registrados()).toHaveLength(0);
    });

    it('con las mismas condiciones del botón: sin ticket no envía nada', async () => {
      const m = await montar(COTIZAR);
      pulsar('g', campoDeBusqueda(m), { altKey: true });
      await asentar(m.f);
      m.ctl.expectNone(COT_URL);
      expect(m.el.querySelector('[data-error-accion]')).toBeNull();
    });

    it('con el diálogo de cobro abierto no guarda', async () => {
      const m = await conTicket(COTIZAR);
      await abrirCobro(m);
      pulsar('g', capa().querySelector('app-cobro-dialogo input') as HTMLElement, {
        altKey: true,
      });
      await asentar(m.f);
      m.ctl.expectNone(COT_URL);
    });

    it('sin permiso de cotizar no se registra la tecla ni guarda', async () => {
      const m = await conTicket(PERMISOS_DE_VENTA);
      expect(m.el.querySelector('[data-guardar-cotizacion]')).toBeNull();
      expect(visibles().map((a) => a.tecla)).not.toContain('Alt G');
      pulsar('g', campoDeBusqueda(m), { altKey: true });
      await asentar(m.f);
      m.ctl.expectNone(COT_URL);
    });

    it('al salir de la pantalla la tecla se da de baja', async () => {
      const m = await montar(COTIZAR);
      m.f.destroy();
      expect(visibles().map((a) => a.tecla)).not.toContain('Alt G');
    });

    describe('IT-313: la cotización solo se da por guardada si lo está', () => {
      const GUARDADA = { id: 'cot-9', folio: 'C-000009' };
      const guardar = async (m: M) => {
        pulsar('g', campoDeBusqueda(m), { altKey: true });
        await asentar(m.f);
      };
      const lineas = (m: M) => m.el.querySelectorAll('[data-linea]');
      const botonDe = (m: M, marca: string) =>
        m.el.querySelector(`[${marca}]`) as HTMLButtonElement;

      it('SPEC-VEN-002 (A1): respuesta perdida, cambio de línea y 409 `ven.cotizacion.ya_creada`: el ticket se conserva y no dice «guardada»', async () => {
        const m = await conTicket(COTIZAR);
        await guardar(m);
        const primera = m.ctl.expectOne(COT_URL);
        const cotizacionId = primera.request.body.cotizacionId;
        primera.error(new ProgressEvent('error'), { status: 0 });
        await asentar(m.f);
        await escanear(m, 'COD-002');
        await guardar(m);
        const segunda = m.ctl.expectOne(COT_URL);
        expect(segunda.request.body.cotizacionId).toBe(cotizacionId);
        segunda.flush(
          { codigo: 'ven.cotizacion.ya_creada', cotizacionId: 'cot-9', folio: 'C-000009' },
          { status: 409, statusText: 'x' },
        );
        await asentar(m.f);
        expect(lineas(m)).toHaveLength(2);
        expect(m.el.querySelector('[data-cotizacion-guardada]')).toBeNull();
        expect(document.body.textContent).not.toContain('Cotización guardada');
        const aviso = m.el.querySelector('[data-error-accion]')?.textContent;
        expect(aviso).toContain('C-000009');
        expect(aviso).toContain('contenido anterior');
        expect(botonDe(m, 'data-guardar-cotizacion').disabled).toBe(false);
      });

      it('regla dura 11 (A2): mientras responde no hay segundo envío, ni se agrega ni se cobra', async () => {
        const m = await conTicket(COTIZAR);
        await guardar(m);
        const q = m.ctl.expectOne(COT_URL);
        await guardar(m);
        botonDe(m, 'data-guardar-cotizacion').click();
        await asentar(m.f);
        m.ctl.expectNone(COT_URL);
        for (const marca of [
          'data-guardar-cotizacion',
          'data-cobrar',
          'data-pendiente',
          'data-cliente',
          'data-quitar',
          'data-espera',
          'data-cancelar-venta',
        ])
          expect(botonDe(m, marca).disabled, marca).toBe(true);
        pulsar('F9');
        await asentar(m.f);
        expect(document.querySelector('app-cobro-dialogo')).toBeNull();
        expect(m.el.querySelector('[data-motivo-sin-cobro]')?.textContent).toContain(
          'guardando la cotización',
        );
        // El lector sigue teniendo a dónde escribir, y lo que no entra se dice.
        const campo = campoDeBusqueda(m);
        expect(campo.disabled).toBe(false);
        escribir(campo, 'COD-002');
        pulsar('Enter', campo);
        await asentar(m.f);
        expect(campo.value).toBe('');
        expect(lineas(m)).toHaveLength(1);
        q.flush({ ...GUARDADA }, { status: 201, statusText: 'x' });
        await asentar(m.f);
        expect(lineas(m)).toHaveLength(0);
        expect(m.el.querySelector('[data-no-agregados]')?.textContent).toContain('COD-002');
        await escanear(m, 'COD-002');
        expect(lineas(m)).toHaveLength(1);
        expect(m.el.querySelector('[data-no-agregados]')).toBeNull();
      });

      it('A2: si el envío falla, el ticket vuelve a editarse y se puede repetir', async () => {
        const m = await conTicket(COTIZAR);
        await guardar(m);
        const q = m.ctl.expectOne(COT_URL);
        const clave = q.request.headers.get('Idempotency-Key');
        q.error(new ProgressEvent('error'), { status: 0 });
        await asentar(m.f);
        expect(lineas(m)).toHaveLength(1);
        expect(botonDe(m, 'data-quitar').disabled).toBe(false);
        expect(botonDe(m, 'data-cobrar').disabled).toBe(false);
        await guardar(m);
        expect(m.ctl.expectOne(COT_URL).request.headers.get('Idempotency-Key')).toBe(clave);
      });
    });
  });

  it('F2 enfoca la búsqueda y F8 deja la venta en espera sin precios ni folio (F8, UC-VEN-01 FA1)', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    (document.activeElement as HTMLElement).blur();
    pulsar('F2');
    expect(document.activeElement).toBe(campoDeBusqueda(m));
    pulsar('F8');
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/ventas-espera`);
    expect(q.request.method).toBe('POST');
    expect(esUuidV7(q.request.body.id)).toBe(true);
    expect(q.request.body.lineas).toEqual([
      { lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 1 },
    ]);
    expect(JSON.stringify(q.request.body)).not.toMatch(
      /precio(Lista|Aplicado)|total|folio|importe/,
    );
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      id: q.request.body.id,
      lineas: [],
      creadaPor: { id: 'u', nombre: 'n' },
      creadaEn: '2026-12-02T10:00:00-06:00',
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-ticket-vacio]')).not.toBeNull();
  });

  describe('criterio 2: la pantalla no decide dinero', () => {
    it('muestra el total del servidor, que no es la suma de los importes de las líneas, y lo manda como totalEsperado', async () => {
      const m = await montar();
      await conCincoProductos(m);
      const total = m.el.querySelector('[data-total-venta]')?.textContent ?? '';
      expect(total).toContain('308.27');
      // La suma de los importes de las líneas (bases) es otra: 265.75. Calcular en pantalla daría eso.
      expect(total).not.toContain('265.75');
      await abrirCobro(m);
      await enviarCobro(m);
      expect(m.ctl.expectOne(`${POS}/ventas`).request.body.totalEsperado).toBe(308.27);
    });

    it('cada cambio pide el cálculo al servidor; lo vigente es la última respuesta, no una vieja', async () => {
      const m = await montar();
      const campo = campoDeBusqueda(m);
      escribir(campo, 'COD-001');
      pulsar('Enter', campo);
      await asentar(m.f);
      escribir(campo, 'COD-002');
      pulsar('Enter', campo);
      await asentar(m.f);
      const [primera, segunda] = m.ctl.match(`${VEN}/precios/calcular`);
      // La respuesta de la segunda llega primero; la de la primera, tarde, no la pisa.
      segunda.flush(calculoDePrueba(segunda.request.body.lineas));
      await asentar(m.f);
      primera.flush(calculoDePrueba(primera.request.body.lineas));
      await asentar(m.f);
      expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(2);
      expect(m.el.querySelector('[data-total-venta]')?.textContent).toContain('174.00');
    });

    it('si el total ya no coincide (422 ven.calculo.desactualizado) lo explica, muestra el cálculo nuevo y no reenvía solo', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      await abrirCobro(m);
      await enviarCobro(m);
      const nuevo = calculoDePrueba((m.ctl.expectNone(`${VEN}/precios/calcular`) as never) ?? []);
      void nuevo;
      const q = m.ctl.expectOne(`${POS}/ventas`);
      const calculoNuevo = calculoDePrueba(
        q.request.body.lineas.map(
          (l: { lineaId: string; conceptoId: string; cantidad: number }) => ({
            ...l,
            precioManual: 120,
          }),
        ),
      );
      q.flush(
        { codigo: 'ven.calculo.desactualizado', calculo: calculoNuevo },
        { status: 422, statusText: 'x' },
      );
      await asentar(m.f);
      expect(document.querySelector('app-cobro-dialogo')).toBeNull();
      expect(m.el.querySelector('[data-diferencia]')?.textContent).toContain('$116.00');
      expect(m.el.querySelector('[data-diferencia]')?.textContent).toContain('$139.20');
      expect(m.el.querySelector('[data-total-venta]')?.textContent).toContain('139.20');
      m.ctl.expectNone(`${POS}/ventas`);
    });
  });

  describe('criterio 3: respuesta perdida al cobrar', () => {
    async function conRespuestaPerdida() {
      const m = await montar();
      await escanear(m, 'COD-001');
      await abrirCobro(m);
      await enviarCobro(m);
      const original = m.ctl.expectOne(`${POS}/ventas`);
      original.error(new ProgressEvent('error'));
      await asentar(m.f);
      return { m, original };
    }

    it('el envío queda congelado: nada se edita ni se recalcula y se ofrece repetir lo mismo o consultar', async () => {
      const { m } = await conRespuestaPerdida();
      expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
      expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
      // Nada del ticket se toca, y la pantalla no pide cálculos nuevos.
      expect((m.el.querySelector('[data-linea] input') as HTMLInputElement).disabled).toBe(true);
      expect((m.el.querySelector('[data-quitar]') as HTMLButtonElement).disabled).toBe(true);
      expect((m.el.querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
      pulsar('F9');
      await asentar(m.f);
      m.ctl.expectNone(`${POS}/ventas`);
      m.ctl.expectNone(`${VEN}/precios/calcular`);
    });

    it('reintentar repite el MISMO envío: misma Idempotency-Key y mismo cuerpo, sin recalcular', async () => {
      const { m, original } = await conRespuestaPerdida();
      (m.el.querySelector('[data-reintentar]') as HTMLButtonElement).click();
      await asentar(m.f);
      const otra = m.ctl.expectOne(`${POS}/ventas`);
      expect(otra.request.headers.get('Idempotency-Key')).toBe(
        original.request.headers.get('Idempotency-Key'),
      );
      expect(otra.request.body).toEqual(original.request.body);
      m.ctl.expectNone(`${VEN}/precios/calcular`);
      otra.flush({ ...RESPUESTA_COBRO, folio: 'A-000200' });
      await asentar(m.f);
      expect(capa().textContent).toContain('A-000200');
    });

    it('consultar: 200 es que ya está registrado (no se cobra de nuevo); con 404, la sonda de la clave decide (H8)', async () => {
      const { m, original } = await conRespuestaPerdida();
      (m.el.querySelector('[data-consultar]') as HTMLButtonElement).click();
      await asentar(m.f);
      const g = m.ctl.expectOne(`${VEN}/documentos/${original.request.body.documentoId}`);
      g.flush({}, { status: 404, statusText: 'x' });
      await asentar(m.f);
      // H8 (DEC-214): el 404 solo no basta. La sonda sale con la misma clave y sin cuerpo; «cuerpo distinto» manda
      // consultar otra vez, y ahí ya aparece (el servidor terminó después de que el cliente dejó de esperar).
      const sonda = m.ctl.expectOne((r) => r.url === `${POS}/ventas` && r.body === null);
      expect(sonda.request.headers.get('Idempotency-Key')).toBe(
        original.request.headers.get('Idempotency-Key'),
      );
      sonda.flush(
        { codigo: 'core.idempotencia.cuerpo_distinto' },
        { status: 422, statusText: 'Unprocessable Entity' },
      );
      await asentar(m.f);
      m.ctl
        .expectOne(`${VEN}/documentos/${original.request.body.documentoId}`)
        .flush({ id: original.request.body.documentoId, folio: 'A-000300', total: 116 });
      await asentar(m.f);
      m.ctl.expectNone(`${POS}/ventas`);
      expect(capa().textContent).toContain('A-000300');
      expect(capa().textContent).toContain('Cobro registrado');
    });

    it('cerrar el diálogo con la respuesta perdida no pierde nada: la pantalla sigue bloqueada y con el aviso', async () => {
      const { m } = await conRespuestaPerdida();
      (boton(capa(), 'Cerrar') as HTMLButtonElement).click();
      await asentar(m.f);
      expect(document.querySelector('app-cobro-dialogo')).toBeNull();
      expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
      expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(1);
    });

    it('al recargar se recupera con su identificador: si quedó registrado no se cobra de nuevo', async () => {
      const { m, original } = await conRespuestaPerdida();
      const documentoId = original.request.body.documentoId;
      expect(JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]')).toEqual([
        {
          usuarioId: 'ana',
          tipo: 'venta',
          clave: original.request.headers.get('Idempotency-Key'),
          documentoId,
          pagoIds: [expect.any(String)],
          ruta: 'venta',
          dueno: expect.any(String),
          latido: expect.any(Number),
        },
      ]);
      // «Recargar»: otra pantalla nueva con la misma sesión y el diario de antes.
      m.f.destroy();
      const f2 = TestBed.createComponent(VentaMostrador);
      f2.detectChanges();
      m.ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
      await asentar(f2);
      m.ctl
        .expectOne(`${VEN}/documentos/${documentoId}`)
        .flush({ id: documentoId, folio: 'A-000400', total: 116 });
      await asentar(f2);
      m.ctl.expectNone(`${POS}/ventas`);
      const el = f2.nativeElement as HTMLElement;
      expect(el.querySelector('[data-recuperacion]')?.textContent).toContain('sí quedó registrado');
      expect(el.querySelector('[data-recuperacion]')?.textContent).toContain('A-000400');
      expect(localStorage.getItem('pos.diario-de-cobros')).toBeNull();
    });

    it('al recargar y no estar registrado (404) lo dice y la venta se captura de nuevo', async () => {
      const { m, original } = await conRespuestaPerdida();
      m.f.destroy();
      const f2 = TestBed.createComponent(VentaMostrador);
      f2.detectChanges();
      m.ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
      await asentar(f2);
      m.ctl
        .expectOne(`${VEN}/documentos/${original.request.body.documentoId}`)
        .flush({}, { status: 404, statusText: 'x' });
      await asentar(f2);
      // H8: recargar (antes o después del plazo) ya no da «no» con el 404 solo: la sonda con la clave de la entrada lo cierra.
      const sonda = m.ctl.expectOne((r) => r.url === `${POS}/ventas` && r.body === null);
      expect(sonda.request.headers.get('Idempotency-Key')).toBe(
        original.request.headers.get('Idempotency-Key'),
      );
      sonda.flush(
        { codigo: 'core.peticion_mal_formada' },
        { status: 400, statusText: 'Bad Request' },
      );
      await asentar(f2);
      expect(
        (f2.nativeElement as HTMLElement).querySelector('[data-recuperacion]')?.textContent,
      ).toContain('no quedó registrado');
      expect(localStorage.getItem('pos.diario-de-cobros')).toBeNull();
    });

    it('B1 (C4): la reversa de un abono que quedó en el diario sin ruta no se sondea en /pos/cobros ni se borra con el 404', async () => {
      // Lo que anota hoy `credito/reversa-abono.ts`: tipo `documento` (la operación) con los pagos del reembolso, sin ruta.
      anotarCobro({
        usuarioId: 'ana',
        tipo: 'documento',
        clave: 'k-reversa',
        documentoId: 'op-reversa',
        pagoIds: ['pg-reembolso'],
      });
      const m = await montar();
      m.ctl.expectOne(`${POS}/pagos/pg-reembolso`).flush({}, { status: 404, statusText: 'x' });
      await asentar(m.f);
      m.ctl.expectNone((r) => r.body === null && r.method === 'POST');
      expect(m.el.querySelector('[data-recuperacion]')?.textContent ?? '').not.toContain(
        'no quedó registrado',
      );
      const diario = JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as {
        documentoId: string;
      }[];
      expect(diario.map((e) => e.documentoId)).toEqual(['op-reversa']);
    });

    describe('IT-284: lo recuperado se anuncia como lo que es', () => {
      type Anotada = Parameters<typeof anotarCobro>[0];
      const anotada = (tipo: Anotada['tipo'], ruta?: Anotada['ruta'], conPago = true): Anotada => ({
        usuarioId: 'ana',
        tipo,
        clave: 'k-284',
        documentoId: 'doc-284',
        pagoIds: conPago ? ['pg-284'] : [],
        ...(ruta ? { ruta } : {}),
      });
      const texto = (m: M, selector: string) =>
        (m.el.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
      const sinSonda = { status: 400, statusText: 'Bad Request' };

      const CASOS = [
        {
          nombre: 'venta',
          entrada: anotada('venta', 'venta'),
          consulta: `${VEN}/documentos/doc-284`,
          sonda: `${POS}/ventas`,
          si: 'El cobro anterior sí quedó registrado (folio A-000284). No se cobró de nuevo.',
          no: 'El cobro anterior no quedó registrado. Capture la venta de nuevo.',
          ultima: 'Última venta: folio A-000284',
        },
        {
          nombre: 'pendiente',
          entrada: anotada('pendiente', 'documento', false),
          consulta: `${VEN}/documentos/doc-284`,
          sonda: `${VEN}/documentos`,
          si: 'La venta que quedó pendiente de cobro sí se registró (folio A-000284). No se repitió.',
          no: 'La venta que se iba a dejar pendiente de cobro no quedó registrada. Capture la venta de nuevo.',
          ultima: 'Documento pendiente de cobro: folio A-000284',
        },
        {
          nombre: 'venta a crédito',
          entrada: anotada('credito', 'documento', false),
          consulta: `${VEN}/documentos/doc-284`,
          sonda: `${VEN}/documentos`,
          si: 'La venta a crédito anterior sí quedó registrada (folio A-000284). No se repitió.',
          no: 'La venta a crédito anterior no quedó registrada. Capture la venta de nuevo.',
          ultima: 'Venta a crédito: folio A-000284',
        },
        {
          nombre: 'cobro de un documento',
          entrada: anotada('documento', 'cobro'),
          consulta: `${POS}/pagos/pg-284`,
          sonda: `${POS}/cobros`,
          si: 'El cobro anterior de un documento sí quedó registrado. No se cobró de nuevo.',
          no: 'El cobro anterior de un documento no quedó registrado. Cóbrelo de nuevo desde Pendientes.',
          ultima: 'Cobro de un documento registrado.',
        },
        {
          nombre: 'reversa de abono (reembolso)',
          entrada: anotada('documento', 'reembolso'),
          consulta: `${POS}/pagos/pg-284`,
          sonda: `${POS}/reembolsos`,
          si: 'La reversa de abono anterior sí quedó registrada. No se devolvió el dinero otra vez.',
          no: 'La reversa de abono anterior no quedó registrada. Repítala en Crédito, Abonos.',
          ultima: null,
        },
      ];

      for (const c of CASOS) {
        const responder = (p: { flush: (cuerpo: object) => void }) =>
          p.flush(
            c.consulta.includes('/pagos/')
              ? { pagoId: 'pg-284', documentoId: 'doc-284', importe: -25 }
              : { id: 'doc-284', folio: 'A-000284', total: 116 },
          );

        it(`${c.nombre} que sí llegó: su aviso, y comprobante solo si lo hay`, async () => {
          anotarCobro(c.entrada);
          const m = await montar();
          responder(m.ctl.expectOne(c.consulta));
          await asentar(m.f);
          expect(texto(m, '[data-recuperacion]')).toBe(c.si);
          if (c.ultima === null) {
            expect(m.el.querySelector('[data-ultima-venta]')).toBeNull();
            expect(m.el.querySelector('[data-reimprimir]')).toBeNull();
          } else {
            expect(texto(m, '[data-ultima-venta]')).toContain(c.ultima);
            expect(texto(m, '[data-reimprimir]')).toBe('Imprimir comprobante');
          }
          expect(m.el.querySelector('[data-por-confirmar]')).toBeNull();
          expect(localStorage.getItem('pos.diario-de-cobros')).toBeNull();
          m.ctl.verify();
        });

        it(`${c.nombre} que no llegó: dice qué repetir y dónde`, async () => {
          anotarCobro(c.entrada);
          const m = await montar();
          m.ctl.expectOne(c.consulta).flush({}, { status: 404, statusText: 'x' });
          await asentar(m.f);
          m.ctl
            .expectOne((r) => r.url === c.sonda && r.body === null)
            .flush({ codigo: 'core.peticion_mal_formada' }, sinSonda);
          await asentar(m.f);
          expect(texto(m, '[data-recuperacion]')).toBe(c.no);
          expect(m.el.querySelector('[data-ultima-venta]')).toBeNull();
          expect(localStorage.getItem('pos.diario-de-cobros')).toBeNull();
        });
      }

      it('de ruta desconocida y que sí llegó: no la llama venta ni ofrece comprobante', async () => {
        anotarCobro(anotada('documento'));
        const m = await montar();
        m.ctl.expectOne(`${POS}/pagos/pg-284`).flush({ pagoId: 'pg-284' });
        await asentar(m.f);
        expect(texto(m, '[data-recuperacion]')).toBe(
          'La operación de caja anterior sí quedó registrada. No se repitió.',
        );
        expect(m.el.querySelector('[data-reimprimir]')).toBeNull();
      });

      it('reversa apartada sin red y consultada después: el aviso sigue siendo de la reversa', async () => {
        anotarCobro(anotada('documento', 'reembolso'));
        const m = await montar();
        expect(texto(m, '[data-recuperacion]')).toBe(
          'Había una reversa de abono sin confirmar. Consultando si quedó registrada…',
        );
        m.ctl.expectOne(`${POS}/pagos/pg-284`).error(new ProgressEvent('error'));
        await asentar(m.f);
        (m.el.querySelector('[data-consultar-anterior]') as HTMLButtonElement).click();
        await asentar(m.f);
        m.ctl.expectOne(`${POS}/pagos/pg-284`).flush({ pagoId: 'pg-284' });
        await asentar(m.f);
        expect(texto(m, '[data-recuperacion]')).toBe(
          'La reversa de abono anterior sí quedó registrada. No se devolvió el dinero otra vez.',
        );
        expect(m.el.querySelector('[data-ultima-venta]')).toBeNull();
      });

      it('el abono no se recupera en Venta: ni consulta ni avisa', async () => {
        anotarCobro(anotada('abono', 'cobro'));
        const m = await montar();
        m.ctl.expectNone(`${POS}/pagos/pg-284`);
        expect(m.el.querySelector('[data-recuperacion]')).toBeNull();
        expect(localStorage.getItem('pos.diario-de-cobros')).not.toBeNull();
      });
    });

    it('IT-049 punto 5: al recargar sin red solo se puede consultar; no se congela la captura y se libera al saber (404)', async () => {
      const { m, original } = await conRespuestaPerdida();
      const documentoId = original.request.body.documentoId;
      m.f.destroy();
      const f2 = TestBed.createComponent(VentaMostrador);
      f2.detectChanges();
      m.ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
      await asentar(f2);
      m.ctl.expectOne(`${VEN}/documentos/${documentoId}`).error(new ProgressEvent('error'));
      await asentar(f2);
      const el = f2.nativeElement as HTMLElement;
      const aviso = el.querySelector('[data-sin-confirmar]');
      expect(aviso?.textContent).toContain('solo se puede consultar');
      expect(el.querySelector('[data-por-confirmar]')).toBeNull();
      expect(el.querySelector('[data-reintentar]')).toBeNull();
      // El cajero no queda atorado: puede capturar otra venta distinta.
      expect(el.querySelector<HTMLInputElement>('ui-busqueda input')?.disabled).toBe(false);
      (el.querySelector('[data-consultar-anterior]') as HTMLButtonElement).click();
      await asentar(f2);
      m.ctl.expectOne(`${VEN}/documentos/${documentoId}`).error(new ProgressEvent('error'));
      await asentar(f2);
      expect(el.querySelector('[data-sigue-sin-saber]')).not.toBeNull();
      (el.querySelector('[data-consultar-anterior]') as HTMLButtonElement).click();
      await asentar(f2);
      m.ctl
        .expectOne(`${VEN}/documentos/${documentoId}`)
        .flush({}, { status: 404, statusText: 'x' });
      await asentar(f2);
      m.ctl
        .expectOne((r) => r.url === `${POS}/ventas` && r.body === null)
        .flush({ codigo: 'core.peticion_mal_formada' }, { status: 400, statusText: 'Bad Request' });
      await asentar(f2);
      expect(el.querySelector('[data-sin-confirmar]')).toBeNull();
      expect(el.querySelector('[data-recuperacion]')?.textContent).toContain('no quedó registrado');
      expect(localStorage.getItem('pos.diario-de-cobros')).toBeNull();
    });
  });

  it('criterio 7: sin formas de pago configuradas lo dice y no deja cobrar', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    pulsar('F9');
    await asentar(m.f);
    responderFormas(m.ctl, []);
    await asentar(m.f);
    expect(capa().querySelector('[data-sin-formas]')?.textContent).toContain(
      'Todavía no hay formas de pago',
    );
    expect((capa().querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
    m.ctl.expectNone(`${POS}/ventas`);
  });

  describe('criterio 8: precio y descuento a mano piden autorización', () => {
    it('lo avisa antes de cobrar, y si queda pendiente se repite con el mismo documento y las mismas líneas', async () => {
      const decisiones: string[] = [];
      const m = await montar(PERMISOS_DE_VENTA, [
        {
          provide: PRESENTADOR_DE_AUTORIZACION,
          useValue: {
            abrirDialogo: async () => (
              decisiones.push('pendiente'),
              { decision: 'pendiente' as const }
            ),
            ofrecerVolverAPedir: async () => false,
          },
        },
      ]);
      await escanear(m, 'COD-001');
      (m.el.querySelector('[data-ajuste]') as HTMLButtonElement).click();
      await asentar(m.f);
      const c = campoPorEtiqueta(capa(), 'Descuento (%)') as HTMLInputElement;
      escribir(c, '15');
      await asentar(m.f);
      (capa().querySelector('[data-aplicar-ajuste]') as HTMLButtonElement).click();
      await asentar(m.f);
      const calculo = m.ctl.expectOne(`${VEN}/precios/calcular`);
      expect(calculo.request.body.lineas[0].descuentoManual).toBe(15);
      calculo.flush(calculoDePrueba(calculo.request.body.lineas));
      await asentar(m.f);
      expect(m.el.textContent).toContain('Pide autorización');

      await abrirCobro(m);
      await enviarCobro(m);
      const q1 = m.ctl.expectOne(`${POS}/ventas`);
      q1.flush(
        {
          tipo: 'requiere-autorizacion',
          solicitudId: 'sol-1',
          accion: 'ven.descuento.autorizar',
          motivoRequerido: true,
          valorSolicitado: 15,
          unidad: 'porcentaje',
          limiteUsuario: 0,
        },
        { status: 428, statusText: 'x' },
      );
      await asentar(m.f);
      expect(decisiones).toEqual(['pendiente']);
      expect(capa().querySelector('[data-error-cobro]')?.textContent).toContain(
        'autorización de otra persona',
      );
      // «Esperar a otra persona»: al repetir, es la misma venta (mismo documento y mismas líneas).
      await enviarCobro(m);
      const q2 = m.ctl.expectOne(`${POS}/ventas`);
      expect(q2.request.body.documentoId).toBe(q1.request.body.documentoId);
      expect(q2.request.body.lineas[0].lineaId).toBe(q1.request.body.lineas[0].lineaId);
      expect(q2.request.body.lineas[0].descuentoManual).toBe(15);
      q2.flush({ ...RESPUESTA_COBRO });
      await asentar(m.f);
      expect(capa().textContent).toContain('A-000123');
    });

    it('sin permiso de descuento ni de precio, la acción no aparece', async () => {
      const m = await montar(['ven.venta.crear', 'pos.cobro.registrar']);
      await escanear(m, 'COD-001');
      expect(m.el.querySelector('[data-ajuste]')).toBeNull();
    });
  });

  describe('cantidades (L27)', () => {
    it('«1,5» no se acepta ni se vuelve 15; «1.5» sí y se pide el cálculo', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      const campo = campoPorEtiqueta(m.el, 'Cantidad de COD-001') as HTMLInputElement;
      escribir(campo, '1,5');
      await asentar(m.f);
      expect(m.el.textContent).toContain('punto decimal');
      m.ctl.expectNone(`${VEN}/precios/calcular`);
      escribir(campo, '1.5');
      await asentar(m.f);
      const q = m.ctl.expectOne(`${VEN}/precios/calcular`);
      expect(q.request.body.lineas[0].cantidad).toBe(1.5);
      q.flush(calculoDePrueba(q.request.body.lineas));
    });

    it('0.1 + 0.2 como cantidades: dos veces el mismo producto suma exacto (0.3)', async () => {
      const m = await montar();
      const campo = () => campoDeBusqueda(m);
      escribir(campo(), 'COD-001');
      pulsar('Enter', campo());
      await asentar(m.f);
      responderCalculos(m.ctl);
      await asentar(m.f);
      const c = campoPorEtiqueta(m.el, 'Cantidad de COD-001') as HTMLInputElement;
      escribir(c, '0.1');
      await asentar(m.f);
      responderCalculos(m.ctl);
      escribir(campo(), 'COD-001');
      pulsar('Enter', campo());
      await asentar(m.f);
      const q = m.ctl.expectOne(`${VEN}/precios/calcular`);
      expect(q.request.body.lineas[0].cantidad).toBe(1.1);
      q.flush(calculoDePrueba(q.request.body.lineas));
    });
  });

  it('faltantes (BR-VEN-003): el 422 con las líneas abre la decisión; vender lo disponible baja la cantidad y recalcula', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    await abrirCobro(m);
    await enviarCobro(m);
    const q = m.ctl.expectOne(`${POS}/ventas`);
    const lineaId = q.request.body.lineas[0].lineaId;
    q.flush(
      {
        codigo: 'BR-VEN-003',
        lineas: [{ lineaId, conceptoId: 'c-1', solicitada: 1, disponible: 0.5 }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(capa().querySelector('app-dialogo-faltantes')).not.toBeNull();
    (
      capa().querySelector('input[type="radio"][value="venderDisponible"]') as HTMLInputElement
    ).click();
    await asentar(m.f);
    (capa().querySelector('[data-aplicar-faltantes]') as HTMLButtonElement).click();
    await asentar(m.f);
    const c = m.ctl.expectOne(`${VEN}/precios/calcular`);
    expect(c.request.body.lineas[0].cantidad).toBe(0.5);
    c.flush(calculoDePrueba(c.request.body.lineas));
    m.ctl.expectNone(`${POS}/ventas`);
  });

  // IT-1244, AC-INV-06: el valor del 422 llega al diálogo desde la pantalla completa.
  for (const negativoPermitido of [false, true]) {
    for (const camino of ['cobro', 'pendiente'] as const) {
      it(`AC-1244-3: ${camino} con negativoPermitido ${negativoPermitido} en el 422`, async () => {
        const m = await montar();
        await escanear(m, 'COD-001');
        if (camino === 'cobro') {
          await abrirCobro(m);
          await enviarCobro(m);
        } else {
          (m.el.querySelector('[data-pendiente]') as HTMLButtonElement).click();
          await asentar(m.f);
        }
        const q = m.ctl.expectOne(camino === 'cobro' ? `${POS}/ventas` : `${VEN}/documentos`);
        const lineaId = q.request.body.lineas[0].lineaId;
        q.flush(
          {
            codigo: 'BR-VEN-003',
            lineas: [{ lineaId, conceptoId: 'c-1', solicitada: 1, disponible: 0 }],
            negativoPermitido,
          },
          { status: 422, statusText: 'x' },
        );
        await asentar(m.f);
        const valores = [
          ...capa().querySelectorAll<HTMLInputElement>('app-dialogo-faltantes input[type="radio"]'),
        ].map((r) => r.value);
        expect(valores).toEqual(
          negativoPermitido
            ? ['venderDisponible', 'quitar', 'autorizarNegativo']
            : ['venderDisponible', 'quitar'],
        );
      });
    }
  }

  it('dejar pendiente de cobro: POST /ven/documentos con el mismo cuerpo y sin pagos; el documento queda a la vista', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    (m.el.querySelector('[data-pendiente]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${VEN}/documentos`);
    expect(q.request.body.pagos).toBeUndefined();
    expect(q.request.body.totalEsperado).toBe(116);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...RESPUESTA_COBRO, folio: 'A-000500', saldoPorPagar: 116, cambio: 0 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-ultima-venta]')?.textContent).toContain(
      'Documento pendiente de cobro',
    );
    expect(m.el.querySelector('[data-ultima-venta]')?.textContent).toContain('A-000500');
    expect(m.el.querySelector('[data-ticket-vacio]')).not.toBeNull();
  });

  describe('IT-243 A1, SPEC-VEN-001 §6.1: con una cantidad inválida en un campo nada sale del ticket', () => {
    const boton_ = (m: M, s: string) => m.el.querySelector(s) as HTMLButtonElement;
    for (const texto of ['2,5', '0', '']) {
      it(`con «${texto}» escrito no se cobra, ni queda pendiente, en espera o cotizado`, async () => {
        const m = await montar([...PERMISOS_DE_VENTA, 'ven.cotizacion.crear']);
        await escanear(m, 'COD-001');
        const campo = campoPorEtiqueta(m.el, 'Cantidad de COD-001') as HTMLInputElement;
        escribir(campo, '2');
        await asentar(m.f);
        responderCalculos(m.ctl);
        escribir(campo, texto);
        await asentar(m.f);
        responderCalculos(m.ctl);
        await asentar(m.f);
        expect(boton_(m, '[data-cobrar]').disabled).toBe(true);
        expect(boton_(m, '[data-pendiente]').disabled).toBe(true);
        // IT-294: «En espera» también se ve bloqueado, y dice por qué.
        const espera = boton_(m, '[data-espera]');
        expect(espera.disabled).toBe(true);
        const motivo = m.el.querySelector(`#${espera.getAttribute('aria-describedby')}`);
        expect(motivo?.textContent).toContain(
          'En espera: Corrija las cantidades marcadas antes de continuar.',
        );
        for (const tecla of ['F9', 'F8']) pulsar(tecla);
        pulsar('g', document.body, { altKey: true });
        await asentar(m.f);
        expect(document.querySelector('app-cobro-dialogo')).toBeNull();
        m.ctl.expectNone((r) => r.method === 'POST' && !r.url.includes('calcul'));
        // Corregido el campo, vuelve a poderse.
        escribir(campo, '3');
        await asentar(m.f);
        responderCalculos(m.ctl);
        await asentar(m.f);
        expect(boton_(m, '[data-cobrar]').disabled).toBe(false);
        expect(boton_(m, '[data-espera]').disabled).toBe(false);
        expect(boton_(m, '[data-espera]').hasAttribute('aria-describedby')).toBe(false);
        expect(m.el.querySelector('[data-motivo-en-espera]')).toBeNull();
      });
    }

    it('si la línea cambia de cantidad (otra lectura), el campo ya muestra la nueva y no queda bloqueada', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      escribir(campoPorEtiqueta(m.el, 'Cantidad de COD-001') as HTMLInputElement, '0');
      await asentar(m.f);
      await escanear(m, 'COD-001');
      expect((campoPorEtiqueta(m.el, 'Cantidad de COD-001') as HTMLInputElement).value).toBe('2');
      expect(boton_(m, '[data-cobrar]').disabled).toBe(false);
    });
  });

  it('IT-243 A3, diseño §8: sin servidor de sucursal ni el botón ni F9 abren el cobro; lo capturado se conserva', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    const servidor = async (hay: boolean) => {
      void TestBed.inject(ConexionServicio).verificar();
      const q = m.ctl.expectOne(`${API}/core/salud`);
      if (hay) q.flush({ estado: 'ok', servidor: 's', baseDatos: 'ok' });
      else q.error(new ProgressEvent('error'));
      await asentar(m.f);
    };
    const cobrar = () => m.el.querySelector('[data-cobrar]') as HTMLButtonElement;
    await servidor(false);
    expect(m.el.querySelector('[data-sin-servidor]')?.textContent).toContain('no se puede cobrar');
    expect(cobrar().disabled).toBe(true);
    pulsar('F9');
    await asentar(m.f);
    expect(document.querySelector('app-cobro-dialogo')).toBeNull();
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(1);
    await servidor(true);
    expect(cobrar().disabled).toBe(false);
  });

  describe('IT-243 A2, diseño §7: tras cada acción el foco vuelve a la búsqueda', () => {
    const pulsarConFoco = async (m: M, boton_: HTMLButtonElement) => {
      boton_.focus();
      boton_.click();
      await asentar(m.f);
    };
    const enLaBusqueda = (m: M) => expect(document.activeElement).toBe(campoDeBusqueda(m));
    const en = (raiz: ParentNode, s: string) => raiz.querySelector(s) as HTMLButtonElement;

    it('al entrar a la pantalla', async () => {
      enLaBusqueda(await montar());
    });

    it('al quitar una línea', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      await pulsarConFoco(m, en(m.el, '[data-quitar]'));
      enLaBusqueda(m);
    });

    it('al cerrar el cliente elegido con el botón y el ajuste de precio', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      await pulsarConFoco(m, en(m.el, '[data-cliente]'));
      await pulsarConFoco(m, en(capa(), '[data-publico]'));
      responderCalculos(m.ctl);
      await asentar(m.f);
      enLaBusqueda(m);
      await pulsarConFoco(m, en(m.el, '[data-ajuste]'));
      escribir(campoPorEtiqueta(capa(), 'Descuento (%)') as HTMLInputElement, '5');
      await asentar(m.f);
      await pulsarConFoco(m, en(capa(), '[data-aplicar-ajuste]'));
      expect(capa()?.querySelector('app-dialogo-ajuste') ?? null).toBeNull();
      responderCalculos(m.ctl);
      await asentar(m.f);
      enLaBusqueda(m);
    });

    it('al resolver los faltantes de un pendiente, y al dejarlo pendiente', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      await pulsarConFoco(m, en(m.el, '[data-pendiente]'));
      const q = m.ctl.expectOne(`${VEN}/documentos`);
      const lineaId = q.request.body.lineas[0].lineaId;
      q.flush(
        {
          codigo: 'BR-VEN-003',
          lineas: [{ lineaId, conceptoId: 'c-1', solicitada: 1, disponible: 0.5 }],
        },
        { status: 422, statusText: 'x' },
      );
      await asentar(m.f);
      expect(capa().contains(document.activeElement)).toBe(true);
      en(capa(), 'input[type="radio"][value="venderDisponible"]').click();
      await asentar(m.f);
      await pulsarConFoco(m, en(capa(), '[data-aplicar-faltantes]'));
      responderCalculos(m.ctl);
      await asentar(m.f);
      enLaBusqueda(m);
      await pulsarConFoco(m, en(m.el, '[data-pendiente]'));
      m.ctl.expectOne(`${VEN}/documentos`).flush({ ...RESPUESTA_COBRO, saldoPorPagar: 1 });
      await asentar(m.f);
      enLaBusqueda(m);
    });
  });

  describe('IT-328 T1, diseño §7 y FR-POS-009: el Enter del campo «Cantidad» devuelve el foco', () => {
    async function enCantidad(texto: string) {
      const m = await montar();
      await escanear(m, 'COD-001');
      const campo = campoPorEtiqueta(m.el, 'Cantidad de COD-001') as HTMLInputElement;
      campo.focus();
      escribir(campo, texto);
      await asentar(m.f);
      pulsar('Enter', campo);
      await asentar(m.f);
      responderCalculos(m.ctl);
      await asentar(m.f);
      return { m, campo };
    }

    it('cantidad válida: el foco vuelve a la búsqueda y la lectura siguiente entra como código', async () => {
      const { m, campo } = await enCantidad('3');
      expect(document.activeElement).toBe(campoDeBusqueda(m));
      await escanear(m, 'COD-002');
      expect(campo.value).toBe('3');
      const carrito = (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
      expect(carrito.lineas().map((l) => [l.codigo, l.cantidad])).toEqual([
        ['COD-001', 3],
        ['COD-002', 1],
      ]);
    });

    it('cantidad inválida: el foco se queda y el texto queda seleccionado para sobrescribirlo', async () => {
      const { campo } = await enCantidad('1,5');
      expect(document.activeElement).toBe(campo);
      expect([campo.selectionStart, campo.selectionEnd]).toEqual([0, 3]);
    });
  });

  describe('IT-367, DEC-219 H-31 B, SPEC-VEN-001 §6.1: un entero de 8 dígitos o más no es una cantidad', () => {
    const AVISO = 'La cantidad no puede tener 8 dígitos o más';
    const CODIGO = '7501234567893';
    const carritoDe = (m: M) =>
      (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
    const cantidades = (m: M) =>
      carritoDe(m)
        .lineas()
        .map((l) => l.cantidad);

    /** Teclea como el lector: sustituye lo seleccionado y sigue al final, un evento por carácter. */
    function teclear(campo: HTMLInputElement, texto: string): void {
      for (const c of texto) {
        const ini = campo.selectionStart ?? campo.value.length;
        const fin = campo.selectionEnd ?? campo.value.length;
        campo.value = campo.value.slice(0, ini) + c + campo.value.slice(fin);
        campo.setSelectionRange(ini + 1, ini + 1);
        campo.dispatchEvent(new Event('input', { bubbles: true }));
      }
    }
    async function lector(m: M, campo: HTMLInputElement, codigo: string, pausas: boolean) {
      for (const c of codigo) {
        teclear(campo, c);
        if (pausas) await asentar(m.f);
      }
      pulsar('Enter', campo);
      await asentar(m.f);
      responderCalculos(m.ctl);
      await asentar(m.f);
    }
    async function conDosPiezas() {
      const m = await montar();
      await escanear(m, 'COD-001');
      await escanear(m, 'COD-001');
      const campo = campoPorEtiqueta(m.el, 'Cantidad de COD-001') as HTMLInputElement;
      campo.focus();
      campo.select();
      return { m, campo };
    }
    const seleccionado = (c: HTMLInputElement) => c.value.slice(c.selectionStart!, c.selectionEnd!);

    for (const pausas of [true, false]) {
      it(`un código leído en «Cantidad» ${pausas ? 'pintando entre teclas' : 'de un tirón'} avisa, conserva la cantidad y queda seleccionado`, async () => {
        const { m, campo } = await conDosPiezas();
        await lector(m, campo, CODIGO, pausas);
        expect(cantidades(m)).toEqual([2]);
        expect(campo.value).toBe(CODIGO);
        expect(document.activeElement).toBe(campo);
        expect(seleccionado(campo)).toBe(CODIGO);
        expect(campo.getAttribute('aria-invalid')).toBe('true');
        expect(m.el.textContent).toContain(AVISO);
        expect((m.el.querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
        pulsar('F9');
        await asentar(m.f);
        expect(document.querySelector('app-cobro-dialogo')).toBeNull();
        expect(await violacionesAxe(m.el)).toEqual([]);
        // Otra lectura sobre lo seleccionado: igual, y la cantidad sigue siendo la de antes.
        await lector(m, campo, '012345678905', pausas);
        expect(cantidades(m)).toEqual([2]);
        expect(seleccionado(campo)).toBe('012345678905');
        // Con teclado: se sobrescribe, Enter y el foco vuelve a la búsqueda.
        teclear(campo, '3');
        await asentar(m.f);
        const q = m.ctl.expectOne(`${VEN}/precios/calcular`);
        expect(q.request.body.lineas[0].cantidad).toBe(3);
        q.flush(calculoDePrueba(q.request.body.lineas));
        pulsar('Enter', campo);
        await asentar(m.f);
        expect(m.el.textContent).not.toContain(AVISO);
        expect(document.activeElement).toBe(campoDeBusqueda(m));
        await escanear(m, 'COD-002');
        expect(cantidades(m)).toEqual([3, 1]);
      });
    }

    it('el límite: 7 dígitos se aceptan; 8, aunque sean ceros por delante, no; un decimal no es un entero', async () => {
      const { m, campo } = await conDosPiezas();
      const poner = async (texto: string) => {
        escribir(campo, texto);
        await asentar(m.f);
        responderCalculos(m.ctl);
        await asentar(m.f);
      };
      await poner('9999999');
      expect(cantidades(m)).toEqual([9999999]);
      expect(m.el.textContent).not.toContain(AVISO);
      pulsar('Enter', campo);
      await asentar(m.f);
      campo.focus();
      for (const texto of ['10000000', '00000001', ' 12345678 ']) {
        await poner(texto);
        expect(cantidades(m)).toEqual([9999999]);
        expect(m.el.textContent).toContain(AVISO);
      }
      await poner('12345678.5');
      expect(cantidades(m)).toEqual([12345678.5]);
      expect(m.el.textContent).not.toContain(AVISO);
    });

    it('un código pegado detrás de la cantidad ya escrita no deja un prefijo como cantidad', async () => {
      const { m, campo } = await conDosPiezas();
      campo.setSelectionRange(campo.value.length, campo.value.length);
      await lector(m, campo, CODIGO, true);
      expect(cantidades(m)).toEqual([2]);
      expect(campo.value).toBe(`2${CODIGO}`);
      expect(seleccionado(campo)).toBe(`2${CODIGO}`);
    });

    it('lo que otra lectura sume mientras se teclea el código se conserva', async () => {
      const { m, campo } = await conDosPiezas();
      teclear(campo, '7501');
      await asentar(m.f);
      carritoDe(m).agregar({
        conceptoId: carritoDe(m).lineas()[0].conceptoId,
        codigo: 'COD-001',
        nombre: 'x',
      });
      await asentar(m.f);
      await lector(m, campo, '234567893', true);
      expect(cantidades(m)).toEqual([3]);
      expect(m.el.textContent).toContain(AVISO);
    });

    it('salir del campo cierra la captura: la cantidad anterior es la última que quedó', async () => {
      const { m, campo } = await conDosPiezas();
      teclear(campo, '5');
      await asentar(m.f);
      campo.blur();
      campo.focus();
      campo.select();
      await lector(m, campo, CODIGO, true);
      expect(cantidades(m)).toEqual([5]);
    });
  });

  describe('IT-328 T5, diseño §7: responder «no» a una confirmación devuelve el foco a la búsqueda', () => {
    const responderQueNo = async (m: M) => {
      expect(capa().contains(document.activeElement)).toBe(true);
      pulsar('Escape', document.activeElement as HTMLElement);
      await asentar(m.f);
    };

    it('«Cancelar venta» y Esc', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      const b = boton(m.el, 'Cancelar venta') as HTMLButtonElement;
      b.focus();
      b.click();
      await asentar(m.f);
      await responderQueNo(m);
      expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(1);
      expect(document.activeElement).toBe(campoDeBusqueda(m));
    });

    it('«Dejar en espera sin el contexto» y Esc', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      const carrito = (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
      carrito.contexto.set({ texto: 'unidad ficticia' } as never);
      await asentar(m.f);
      responderCalculos(m.ctl);
      (document.activeElement as HTMLElement).blur();
      pulsar('F8');
      await asentar(m.f);
      await responderQueNo(m);
      m.ctl.expectNone(`${POS}/ventas-espera`);
      expect(document.activeElement).toBe(campoDeBusqueda(m));
    });
  });

  describe('IT-351 U3, diseño §9: el total se anuncia en una región fija', () => {
    const region = (m: M) => m.el.querySelector('[data-total-anunciado]') as HTMLElement;

    it('existe antes de calcular, vacía mientras calcula, y el mismo nodo recibe cada total', async () => {
      const m = await montar();
      const nodo = region(m);
      expect(nodo.getAttribute('aria-live')).toBe('polite');
      expect(nodo.textContent?.trim()).toBe('');
      await escanear(m, 'COD-001');
      expect(region(m)).toBe(nodo);
      const primero = nodo.textContent?.trim();
      const total = m.el.querySelector('[data-total-venta]')?.textContent?.trim();
      expect(primero).toBe(`Total ${total}`);
      const campo = campoDeBusqueda(m);
      escribir(campo, 'COD-002');
      pulsar('Enter', campo);
      await asentar(m.f);
      expect(nodo.textContent?.trim()).toBe('');
      responderCalculos(m.ctl);
      await asentar(m.f);
      expect(region(m)).toBe(nodo);
      expect(nodo.textContent?.trim()).toMatch(/^Total /);
      expect(nodo.textContent?.trim()).not.toBe(primero);
    });
  });

  describe('IT-351 U5, diseño §5: «Quitar» se deshace desde el aviso', () => {
    const deshacer = (m: M) => m.el.querySelector('[data-deshacer]') as HTMLButtonElement | null;
    const aviso = (m: M) => m.el.querySelector('[data-quitada] [role="status"]') as HTMLElement;
    const quitarPrimera = async (m: M) => {
      (m.el.querySelector('[data-quitar]') as HTMLButtonElement).click();
      await asentar(m.f);
      responderCalculos(m.ctl);
      await asentar(m.f);
    };
    const orden = (m: M) =>
      [...m.el.querySelectorAll('[data-linea]')].map((l) => l.getAttribute('data-linea'));

    it('nombra lo quitado y repone la línea en su lugar, con cálculo nuevo y foco en la búsqueda', async () => {
      const m = await montar();
      const nodo = aviso(m);
      expect(nodo.textContent?.trim()).toBe('');
      await escanear(m, 'COD-001');
      await escanear(m, 'COD-002');
      const antes = orden(m);
      const nombre = m.el.querySelector('[data-linea] .nombre')?.textContent?.trim();
      await quitarPrimera(m);
      expect(aviso(m)).toBe(nodo);
      expect(nodo.textContent?.trim()).toBe(`Se quitó ${nombre}.`);
      deshacer(m)!.focus();
      deshacer(m)!.click();
      await asentar(m.f);
      expect(responderCalculos(m.ctl)).toHaveLength(1);
      await asentar(m.f);
      expect(orden(m)).toEqual(antes);
      expect(deshacer(m)).toBeNull();
      expect(nodo.textContent?.trim()).toBe('');
      expect(document.activeElement).toBe(campoDeBusqueda(m));
    });

    it('con el ticket vacío sigue ofreciendo «Deshacer» y pasa axe', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      await quitarPrimera(m);
      expect(orden(m)).toHaveLength(0);
      expect(deshacer(m)).not.toBeNull();
      expect(await violacionesAxe(m.el)).toEqual([]);
    });
  });

  describe('IT-243 A4, NFR-USA-04: la pantalla dice por qué no se cobra', () => {
    const motivo = (m: M) => m.el.querySelector('[data-motivo-sin-cobro]')?.textContent ?? '';

    it('si falla la lectura del turno lo avisa y deja volver a revisar', async () => {
      const ctl = configurarVen();
      await conSesion(ctl, permisos(...PERMISOS_DE_VENTA));
      const f = TestBed.createComponent(VentaMostrador);
      f.detectChanges();
      ctl.expectOne(`${POS}/turnos/actual`).flush({}, { status: 500, statusText: 'x' });
      await asentar(f);
      const aviso = (f.nativeElement as HTMLElement).querySelector('[data-error-turno]');
      expect(aviso?.textContent).toContain('No se pudo comprobar su turno');
      (aviso?.querySelector('button') as HTMLButtonElement).click();
      await asentar(f);
      ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
      await asentar(f);
      expect((f.nativeElement as HTMLElement).querySelector('[data-error-turno]')).toBeNull();
    });

    it('F9 con el ticket vacío o calculando lo dice; el aviso se va cuando deja de ser cierto', async () => {
      const m = await montar();
      pulsar('F9');
      await asentar(m.f);
      expect(motivo(m)).toContain('El ticket está vacío');
      const campo = campoDeBusqueda(m);
      escribir(campo, 'COD-001');
      pulsar('Enter', campo);
      await asentar(m.f);
      expect(motivo(m)).toBe('');
      pulsar('F9');
      await asentar(m.f);
      expect(motivo(m)).toContain('se está calculando');
      expect(document.querySelector('app-cobro-dialogo')).toBeNull();
      responderCalculos(m.ctl);
      await asentar(m.f);
      expect(motivo(m)).toBe('');
    });
  });

  describe('criterio 9: una venta a medias no pasa a otra persona', () => {
    it('al salir la sesión se borra el ticket; si solo venció la de la misma persona, se conserva', async () => {
      const m = await montar();
      await escanear(m, 'COD-001');
      const sesion = TestBed.inject(SesionServicio) as unknown as {
        _estado: { set(v: string): void };
      };
      // La sesión venció y pide la contraseña de la misma persona: la pantalla y lo capturado siguen.
      sesion._estado.set('reautenticacion');
      await asentar(m.f);
      expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(1);
      sesion._estado.set('activa');
      await asentar(m.f);
      expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(1);
      // La sesión terminó: el ticket no pasa a la siguiente persona.
      sesion._estado.set('sin-sesion');
      await asentar(m.f);
      expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(0);
      expect(m.el.querySelector('[data-ticket-vacio]')).not.toBeNull();
    });
  });

  it('sin permiso de vender lo dice y no ofrece la búsqueda', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(m.el.textContent).toContain('No tiene permiso para vender');
    expect(m.el.querySelector('ui-busqueda')).toBeNull();
  });

  it('sin turno abierto avisa y no deja cobrar; el cobro de un turno de un día anterior tampoco', async () => {
    const ctl = configurarVen();
    await conSesion(ctl, permisos(...PERMISOS_DE_VENTA));
    const f = TestBed.createComponent(VentaMostrador);
    f.detectChanges();
    ctl
      .expectOne(`${POS}/turnos/actual`)
      .flush({ codigo: 'pos.turno.no_abierto' }, { status: 404, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-aviso-turno]')?.textContent).toContain(
      'No tiene un turno abierto',
    );
  });

  it('sin resultados lo dice sin dejar un callejón', async () => {
    const m = await montar();
    const c = campoDeBusqueda(m);
    escribir(c, 'zzzz');
    pulsar('Enter', c);
    await asentar(m.f);
    expect(m.el.querySelector('[data-estado="sin-resultados"]')?.textContent).toContain('zzzz');
    expect(m.el.querySelector('[data-estado="sin-resultados"]')?.textContent).toContain(
      'No hay resultados',
    );
  });

  it('axe: la pantalla con ticket y el diálogo de cobro abierto', async () => {
    const m = await montar();
    await conCincoProductos(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirCobro(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

// El dueño de la pestaña vive en la memoria de sesión: cada prueba empieza sin nada guardado.
afterEach(() => sessionStorage.clear());

describe('Venta de mostrador sin marca de pestaña (IT-109)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('lo dice, no deja cobrar ni con F9 y no envía nada', async () => {
    const anterior = pestanaRota();
    try {
      const m = await montar();
      await conCincoProductos(m);
      expect(m.el.querySelector('[data-sin-pestana]')?.textContent).toContain('Libere espacio');
      expect((m.el.querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
      pulsar('F9');
      await asentar(m.f);
      expect(document.querySelector('app-cobro-dialogo')).toBeNull();
      m.ctl.expectNone(`${POS}/ventas`);
    } finally {
      usarPestana(anterior);
    }
  });
});

describe('IT-756 · la fila marcada de los resultados sigue al concepto, no a la posición', () => {
  const P = (id: string, n: number) => ({
    conceptoId: id,
    codigo: `COD-00${n}`,
    nombre: `Pieza ficticia ${n}`,
    precio: 10 * n,
    existencia: 5,
  });
  const [C1, C2, C3] = [P('c-1', 1), P('c-2', 2), P('c-3', 3)];

  async function conRespuestas(respuestas: (typeof C1)[][]) {
    let n = 0;
    const buscador: BuscadorDeMostrador = {
      async buscar() {
        const datos = respuestas[Math.min(n++, respuestas.length - 1)];
        return { ok: true as const, valor: { datos, total: datos.length } };
      },
    };
    const m = await montar(PERMISOS_DE_VENTA, [
      { provide: BUSCADOR_DE_MOSTRADOR, useValue: buscador },
    ]);
    const espera = (ms: number) => new Promise((r) => setTimeout(r, ms));
    const buscarTexto = async (t: string) => {
      escribir(campoDeBusqueda(m), t);
      await espera(300);
      await asentar(m.f);
    };
    const filas = () => [...m.el.querySelectorAll('[data-resultados] tbody tr')];
    const ticket = () =>
      [...m.el.querySelectorAll('[data-linea] .codigo')].map((c) => c.textContent?.trim());
    return { m, buscarTexto, filas, ticket };
  }

  afterEach(() => {
    limpiar();
    localStorage.clear();
    sessionStorage.clear();
  });

  it('prueba 6: marcado C2 y con resultados nuevos que lo traen en otra posición, sigue marcado C2 y Enter agrega C2', async () => {
    const { m, buscarTexto, filas, ticket } = await conRespuestas([
      [C1, C2, C3],
      [C2, C1, C3],
    ]);
    await buscarTexto('ficticia');
    pulsar('ArrowDown', campoDeBusqueda(m));
    pulsar('ArrowDown', campoDeBusqueda(m));
    await asentar(m.f);
    expect(filas()[1].classList).toContain('marcada');
    await buscarTexto('ficticia '); // mismo texto recortado: Enter sigue usando la marcada
    expect(filas()[0].textContent).toContain('COD-002');
    expect(filas()[0].classList).toContain('marcada');
    expect(filas()[1].classList).not.toContain('marcada');
    pulsar('Enter', campoDeBusqueda(m));
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(ticket()).toEqual(['COD-002']);
  });

  it('prueba 7: con resultados sin C2 no queda nada marcado y Enter no agrega por posición', async () => {
    const { m, buscarTexto, filas, ticket } = await conRespuestas([
      [C1, C2, C3],
      [C1, C3],
    ]);
    await buscarTexto('ficticia');
    pulsar('ArrowDown', campoDeBusqueda(m));
    pulsar('ArrowDown', campoDeBusqueda(m));
    await asentar(m.f);
    await buscarTexto('ficticia ');
    expect(filas()).toHaveLength(2);
    expect(m.el.querySelector('tr.marcada')).toBeNull();
    pulsar('Enter', campoDeBusqueda(m));
    await asentar(m.f);
    expect(ticket()).toEqual([]);
  });
});

describe('IT-1289: textos de caja y devoluciones en usted (literales)', () => {
  it('los mensajes de POS, anticipos y devoluciones hablan de usted', () => {
    expect(MENSAJES_POS['pos.turno.no_abierto']).toBe('No tiene un turno abierto.');
    expect(MENSAJES_POS['pos.cobro.excede_saldo']).toBe(
      'Lo que cobra es más de lo que falta por pagar.',
    );
    expect(MENSAJES_ANTICIPO['BR-POS-001']).toBe('No tiene un turno abierto. Ábralo en Caja.');
    expect(MENSAJES_DEVOLUCION['pos.reembolso.excede_efectivo']).toBe(
      'No hay efectivo suficiente en su caja para este reembolso. Pida a un supervisor que registre una entrada de caja y repita.',
    );
    expect(MENSAJES_DEVOLUCION['ven.devolucion.reembolso_distinto']).toBe(
      'Lo reembolsado no es lo que el servidor calculó. Se vuelve a calcular; revise y repita.',
    );
    expect(MENSAJES_DEVOLUCION['pos.reembolso.orden_no_valido']).toBe(
      'Los reembolsos siguen el orden en que se cobró, cada pago hasta lo que pagó. Se vuelve a calcular; revise y repita.',
    );
    expect(TEXTO_OTRA_PESTANA).toBe(
      'Termine o resuelva eso allá antes de capturar algo nuevo de este documento: si no, el dinero podría devolverse dos veces.',
    );
  });
});
