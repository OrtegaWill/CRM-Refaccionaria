import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { SesionServicio } from '@nucleo';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Pestana } from '@nucleo/comun/pestana';
import { PosServicio } from '@nucleo/pos';
import { VentasServicio } from '@nucleo/ventas';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { POS, VEN, configurarVen, responderFormas } from '../../pruebas/ven';
import { AnticipoRecibir } from './anticipo-recibir';
import { AplicarAnticipoDialogo } from './aplicar-anticipo-dialogo';
import { ControladorDeCobro } from './cobro';
import { CobroDialogo } from './cobro-dialogo';
import type { DatosDelDialogoDeCobro } from './cobro-dialogo';
import { DialogoDeCliente } from './dialogos-venta';

/**
 * Teclado completo en los diálogos del cobro (IT-964; hallazgo de IT-919; diseno-interfaz.md §7 y §9, NFR-USA-01):
 * cobro, aplicar anticipo y recibir anticipo. Mismo formato que `ventas/teclado.spec.ts`. Equivalencia, no verificación
 * directa: jsdom no simula Enter sobre un botón ni Tab; (a) «se abre con Enter» queda garantizado por ser un BUTTON
 * nativo, (b) el orden de Tab se verifica como orden del DOM y (c) Enter es el evento `submit` del formulario (o el clic
 * del botón nativo en el diálogo de aplicar, que no es formulario). Sin esperas fijas: el foco y las respuestas se esperan
 * por estado. Datos ficticios; sin cambios de producto.
 */
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), select:not([disabled]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
const TOPE = 30000;
const MIA: Pestana = { dueno: () => 'mia', lista: Promise.resolve(), vivaDe: async () => null };
const COBROS = `${POS}/cobros`;
const APLICAR = `${VEN}/anticipos/an-1/aplicar`;

const DOCUMENTO = {
  id: 'doc-1',
  folio: 'VM-000001',
  estado: 'confirmado',
  saldoPorPagar: 300,
  moneda: 'MXN',
  version: 4,
  lineas: [],
};
const ANTICIPO = {
  id: 'an-1',
  folio: 'AN-000001',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  importe: 500,
  aplicado: 0,
  devuelto: 0,
  saldo: 500,
  estado: 'vigente',
  moneda: 'MXN',
  version: 2,
  creadoEn: '2026-12-03T10:00:00-06:00',
};

@Component({ selector: 'app-anfitrion-de-prueba', template: '' })
class Anfitrion {}

interface Montaje {
  f: ComponentFixture<unknown>;
  ctl: HttpTestingController;
  /** Cuántas veces cerró el diálogo con un resultado. */
  cierres: unknown[];
}

interface Caso {
  nombre: string;
  /** Monta el anfitrión y deja en `abrir` lo que abre el diálogo. */
  montar(): Promise<Montaje & { abrir: () => void }>;
  /** Responde lo que el diálogo pide al abrirse. */
  alAbrir(m: Montaje): Promise<void>;
  /** Captura lo mínimo para que el envío salga. */
  llenar(m: Montaje): Promise<void>;
  /** Selector del botón de envío dentro del diálogo. */
  envio: string;
  /** Orden de Tab esperado entre estos controles (selector o `texto:…`). */
  orden: string[];
  /** Si el envío es lo último de Tab. */
  envioUltimo: boolean;
  /** Escritura al servidor; sin ella, el diálogo solo entrega lo capturado al cerrar. */
  escritura?: { metodo: string; url: string };
  verificar(cuerpo: Record<string, unknown>): void;
  /** Cómo se pulsa Enter sobre el envío. */
  enter(envio: HTMLButtonElement): void;
}

const dialogo = () => capa().querySelector('.ui-dialogo') as HTMLElement | null;
const esc = (raiz: HTMLElement) =>
  raiz.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );
const clave = (q: { request: { headers: { get(n: string): string | null } } }) =>
  q.request.headers.get('Idempotency-Key');
const enterDeFormulario = (envio: HTMLButtonElement) => envio.closest('form')!.requestSubmit();
const buscar = (raiz: HTMLElement, sel: string): HTMLElement | undefined =>
  sel.startsWith('texto:')
    ? Array.from(raiz.querySelectorAll<HTMLElement>('button')).find(
        (b) => b.textContent?.trim() === sel.slice(6),
      )
    : (raiz.querySelector<HTMLElement>(sel) ?? undefined);

let abridores: HTMLElement[] = [];
/** Quien abre el diálogo es un botón nativo enfocado, como el de la pantalla que lo invoca. */
function abridorNativo(texto: string, abrir: () => void): HTMLButtonElement {
  const b = document.createElement('button');
  b.type = 'button';
  b.textContent = texto;
  b.addEventListener('click', abrir);
  document.body.appendChild(b);
  abridores.push(b);
  return b;
}

async function montarAnfitrion(configuracion: Record<string, boolean>, ...perm: string[]) {
  const ctl = configurarVen([], { banderas: configuracion });
  await conSesion(ctl, permisos(...perm));
  const f = TestBed.createComponent(Anfitrion);
  f.detectChanges();
  return { f, ctl };
}

const CASOS: Caso[] = [
  {
    nombre: 'cobro',
    async montar() {
      const { f, ctl } = await montarAnfitrion(
        { venPos: true, core002: true, cotizaciones: true, devoluciones: true },
        'pos.cobro.registrar',
      );
      const cierres: unknown[] = [];
      const controlador = new ControladorDeCobro(
        TestBed.inject(PosServicio),
        TestBed.inject(VentasServicio),
        () => TestBed.inject(SesionServicio).usuario(),
      );
      const datos: DatosDelDialogoDeCobro = {
        controlador,
        total: 314.24,
        moneda: 'MXN',
        etiquetaTotal: 'Total',
        parcial: false,
        enviar: async (pagos) =>
          controlador.cobrarDocumento({
            documentoTipo: 'ven.documento',
            documentoId: 'doc-1',
            pagos,
          }),
      };
      return {
        f,
        ctl,
        cierres,
        abrir: () => {
          const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(CobroDialogo, {
            titulo: 'Cobrar',
            datos,
          });
          ref.cerrado.subscribe((r) => cierres.push(r));
        },
      };
    },
    async alAbrir(m) {
      await asentar(m.f);
      responderFormas(m.ctl);
      await asentar(m.f);
    },
    async llenar() {
      /* Enter sin importes cobra el total en efectivo exacto: no hay nada que capturar */
    },
    envio: '[data-cobrar]',
    orden: ['[data-cancelar]', '[data-cobrar]'],
    envioUltimo: true,
    escritura: { metodo: 'POST', url: COBROS },
    verificar: (c) =>
      expect(c).toEqual({
        documentoTipo: 'ven.documento',
        documentoId: 'doc-1',
        pagos: [{ pagoId: expect.any(String), formaPagoId: 'EFE', importe: 314.24 }],
      }),
    enter: enterDeFormulario,
  },
  {
    nombre: 'aplicar anticipo',
    async montar() {
      usarPestana(MIA);
      const { f, ctl } = await montarAnfitrion(
        { venPos: true, anticipos: true },
        'ven.anticipo.recibir',
        'pos.cobro.registrar',
      );
      return {
        f,
        ctl,
        cierres: [],
        abrir: () => {
          TestBed.inject(SuperposicionServicio).abrirDialogo(AplicarAnticipoDialogo, {
            titulo: 'Anticipos para VM-000001',
            datos: { documentoId: 'doc-1', folio: 'VM-000001', clienteId: 'cl-1' },
          });
        },
      };
    },
    async alAbrir(m) {
      await asentar(m.f);
      const doc = await vi.waitFor(() => m.ctl.expectOne(`${VEN}/documentos/doc-1`), {
        timeout: 10000,
      });
      doc.flush(DOCUMENTO);
      m.ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
      await asentar(m.f);
    },
    async llenar(m) {
      await elegirOpcion(() => asentar(m.f), capa(), 'Anticipo', 'AN-000001');
    },
    envio: '[data-aplicar]',
    // «Aplicar» no es el último: va entre los campos y las salidas del diálogo (por diseño, no es formulario).
    orden: ['input', '[data-aplicar]', '[data-dejar]', '[data-cobrar-resto]'],
    envioUltimo: false,
    escritura: { metodo: 'POST', url: APLICAR },
    verificar: (c) =>
      expect(c).toEqual({
        aplicacionId: expect.any(String),
        documentoId: 'doc-1',
        importe: 300,
        version: 2,
      }),
    enter: (envio) => envio.click(),
  },
  {
    nombre: 'recibir anticipo',
    async montar() {
      const { f, ctl } = await montarAnfitrion({ anticipos: true }, 'ven.anticipo.recibir');
      const cierres: unknown[] = [];
      const svc = TestBed.inject(SuperposicionServicio);
      const original = svc.abrirDialogo.bind(svc);
      // Elegir cliente abre otro diálogo: aquí responde un cliente ficticio y los demás se abren de verdad.
      vi.spyOn(svc, 'abrirDialogo').mockImplementation(((componente: unknown, ...resto: never[]) =>
        componente === DialogoDeCliente
          ? ({
              cerrado: of({ cliente: { id: 'cl-1', nombre: 'Cliente de prueba' } }),
            } as never)
          : (original as (...a: unknown[]) => unknown)(componente, ...resto)) as never);
      return {
        f,
        ctl,
        cierres,
        abrir: () => {
          const ref = svc.abrirDialogo(AnticipoRecibir, { titulo: 'Recibir anticipo' });
          ref.cerrado.subscribe((r) => cierres.push(r));
        },
      };
    },
    async alAbrir() {
      /* no pide nada al abrirse */
    },
    async llenar(m) {
      capa().querySelector<HTMLButtonElement>('[data-elegir-cliente]')!.click();
      await asentar(m.f);
      escribir(campoPorEtiqueta(capa(), 'Importe del anticipo'), '500');
      await asentar(m.f);
    },
    envio: '[data-continuar]',
    orden: ['texto:Cancelar', '[data-continuar]'],
    envioUltimo: true,
    verificar: () => undefined,
    enter: enterDeFormulario,
  },
];

describe('Teclado completo en los diálogos del cobro (IT-964; diseno-interfaz.md §7 y §9, NFR-USA-01)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    for (const b of abridores) b.remove();
    abridores = [];
    localStorage.clear();
    vi.restoreAllMocks();
  });

  /** Monta, enfoca el botón nativo que abre, lo pulsa y responde lo que el diálogo pide. */
  async function abrir(c: Caso) {
    const m = await c.montar();
    const abridor = abridorNativo(`Abrir ${c.nombre}`, m.abrir);
    expect(abridor.tagName, 'el botón que abre debe ser un BUTTON nativo').toBe('BUTTON');
    abridor.focus();
    abridor.click();
    await asentar(m.f);
    await c.alAbrir(m);
    await asentar(m.f);
    const contenedor = dialogo();
    expect(contenedor, `«${c.nombre}» no se abrió`).not.toBeNull();
    return { m, abridor, contenedor: contenedor! };
  }

  for (const c of CASOS) {
    it(
      `${c.nombre}: control nativo, sin tabindex positivo, orden de Tab lógico y axe limpio`,
      async () => {
        const { m, contenedor } = await abrir(c);
        await c.llenar(m);
        const envio = contenedor.querySelector(c.envio) as HTMLButtonElement | null;
        expect(envio, 'no hay botón de envío').not.toBeNull();
        expect(envio!.tagName, 'el envío debe ser un BUTTON nativo').toBe('BUTTON');
        expect(envio!.disabled, 'el envío debe estar habilitado con lo capturado').toBe(false);
        const raiz =
          envio!.closest('form') ?? contenedor.querySelector('.formulario') ?? contenedor;
        const controles = Array.from(raiz.querySelectorAll<HTMLElement>(FOCALIZABLES));
        expect(controles.length).toBeGreaterThan(1);
        expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
        expect(raiz.querySelector('[onclick]')).toBeNull();
        const operables = Array.from(
          raiz.querySelectorAll<HTMLElement>(
            'button:not([disabled]):not([role="radio"]), input:not([disabled]), [role="combobox"]',
          ),
        );
        expect(operables.filter((x) => x.getAttribute('tabindex') === '-1')).toEqual([]);
        // M4: el orden declarado se cumple (p. ej. «Cancelar» antes del envío; «Aplicar» después de sus campos).
        const posiciones = c.orden.map((sel) => {
          const el = buscar(raiz as HTMLElement, sel);
          expect(el, `no hay «${sel}»`).toBeDefined();
          return controles.indexOf(el!);
        });
        expect(
          posiciones.every((p) => p >= 0),
          'todos deben ser focalizables',
        ).toBe(true);
        expect(
          posiciones,
          `orden de Tab inesperado en «${c.nombre}»: ${c.orden.join(' → ')}`,
        ).toEqual([...posiciones].sort((a, b) => a - b));
        if (c.envioUltimo)
          expect(controles[controles.length - 1], 'el envío debe ser el último de Tab').toBe(envio);
        expect(await violacionesAxe(contenedor)).toEqual([]);
      },
      TOPE,
    );

    it(
      `${c.nombre}: Esc cierra sin escribir y el foco vuelve a quien lo abrió`,
      async () => {
        const { m, abridor, contenedor } = await abrir(c);
        esc(contenedor);
        await asentar(m.f);
        expect(dialogo(), 'el diálogo sigue abierto tras Esc').toBeNull();
        // M3: el foco vuelve en una tarea posterior; se espera por el estado.
        await vi.waitFor(() => expect(document.activeElement).toBe(abridor), { timeout: 10000 });
        m.ctl.expectNone((r) => r.method !== 'GET');
        // Esc no entrega nada: ni cierre con resultado ni petición.
        expect(m.cierres.filter((x) => x !== undefined)).toEqual([]);
      },
      TOPE,
    );

    it(
      `${c.nombre}: Enter dos veces produce una sola escritura (una sola Idempotency-Key) con lo capturado`,
      async () => {
        const { m, contenedor } = await abrir(c);
        await c.llenar(m);
        const envio = contenedor.querySelector(c.envio) as HTMLButtonElement;
        // M1: la segunda pulsación no debe producir otra petición ni otro cierre.
        c.enter(envio);
        c.enter(envio);
        await asentar(m.f);
        if (!c.escritura) {
          m.ctl.expectNone((r) => r.method !== 'GET');
          expect(m.cierres, 'Enter doble debe entregar una sola vez').toHaveLength(1);
          expect(m.cierres[0]).toEqual({
            cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
            importe: 500,
          });
          return;
        }
        const esperada = (r: { method: string; url: string }) =>
          r.method === c.escritura!.metodo && r.url === c.escritura!.url;
        const qs = await vi.waitFor(
          () => {
            const hallados = m.ctl.match(esperada);
            expect(hallados.length, 'no salió la escritura').toBeGreaterThan(0);
            return hallados;
          },
          { timeout: 10000 },
        );
        expect(qs, 'Enter doble debe escribir una sola vez').toHaveLength(1);
        const q = qs[0]!;
        c.verificar(q.request.body as Record<string, unknown>);
        expect(clave(q), 'falta Idempotency-Key').toBeTruthy();
        q.flush({ codigo: 'x', mensaje: 'x' }, { status: 422, statusText: 'x' });
        await asentar(m.f);
        m.ctl.expectNone(esperada);
      },
      TOPE,
    );

    if (c.escritura) {
      it(
        `${c.nombre}: sin respuesta, el reintento sale con la misma Idempotency-Key y el mismo cuerpo`,
        async () => {
          const { m, contenedor } = await abrir(c);
          await c.llenar(m);
          c.enter(contenedor.querySelector(c.envio) as HTMLButtonElement);
          await asentar(m.f);
          const esperada = (r: { method: string; url: string }) =>
            r.method === c.escritura!.metodo && r.url === c.escritura!.url;
          const primero = await vi.waitFor(() => m.ctl.expectOne(esperada), { timeout: 10000 });
          const claveOriginal = clave(primero);
          expect(claveOriginal).toBeTruthy();
          primero.error(new ProgressEvent('error'), { status: 0 });
          await asentar(m.f);
          // M2: «Reintentar con los mismos datos» no genera una clave nueva.
          const reintentar = await vi.waitFor(
            () => {
              const b = contenedor.querySelector<HTMLButtonElement>('[data-reintentar]');
              expect(b, 'no se ofrece reintentar').not.toBeNull();
              return b!;
            },
            { timeout: 10000 },
          );
          reintentar.click();
          await asentar(m.f);
          const segundo = await vi.waitFor(() => m.ctl.expectOne(esperada), { timeout: 10000 });
          expect(clave(segundo), 'la clave del reintento debe ser la misma').toBe(claveOriginal);
          expect(segundo.request.body).toEqual(primero.request.body);
          segundo.flush({ codigo: 'x', mensaje: 'x' }, { status: 422, statusText: 'x' });
          await asentar(m.f);
        },
        TOPE,
      );
    }
  }

  // M5: sin importe completo, el envío no se habilita ni Enter escribe.
  it(
    'cobro: con importe incompleto el cobro queda deshabilitado y Enter no escribe',
    async () => {
      const c = CASOS[0]!;
      const { m, contenedor } = await abrir(c);
      escribir(campoPorEtiqueta(capa(), 'Tarjeta'), '100');
      await asentar(m.f);
      const envio = contenedor.querySelector('[data-cobrar]') as HTMLButtonElement;
      expect(envio.disabled, 'con lo que falta, cobrar no se habilita').toBe(true);
      c.enter(envio);
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method !== 'GET');
    },
    TOPE,
  );

  it(
    'aplicar anticipo: sin importe el botón «Aplicar» no se habilita y no escribe',
    async () => {
      const c = CASOS[1]!;
      const { m, contenedor } = await abrir(c);
      await c.llenar(m);
      escribir(campoPorEtiqueta(capa(), 'Importe a aplicar'), '');
      await asentar(m.f);
      const envio = contenedor.querySelector('[data-aplicar]') as HTMLButtonElement;
      expect(envio.disabled, 'con importe vacío, aplicar no se habilita').toBe(true);
      c.enter(envio);
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method !== 'GET');
    },
    TOPE,
  );

  it(
    'recibir anticipo: con importe vacío «Continuar al cobro» no se habilita y Enter no cierra',
    async () => {
      const c = CASOS[2]!;
      const { m, contenedor } = await abrir(c);
      await c.llenar(m);
      escribir(campoPorEtiqueta(capa(), 'Importe del anticipo'), '');
      await asentar(m.f);
      const envio = contenedor.querySelector('[data-continuar]') as HTMLButtonElement;
      expect(envio.disabled, 'con importe vacío, continuar no se habilita').toBe(true);
      c.enter(envio);
      await asentar(m.f);
      expect(dialogo(), 'el diálogo no debe cerrarse sin importe').not.toBeNull();
      expect(m.cierres).toEqual([]);
    },
    TOPE,
  );
});
