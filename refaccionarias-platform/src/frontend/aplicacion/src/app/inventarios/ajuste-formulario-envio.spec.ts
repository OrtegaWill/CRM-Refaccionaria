import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { guardarPorReutilizar, soltarPorReutilizar } from '@nucleo/inventarios';
import { NotificacionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CONCEPTO_A, INV, MOTIVO_A, elegirOpcion, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Ajustes } from './ajustes';
import { Traspasos } from './traspasos';

const DIARIO = 'inv.diario-de-solicitudes';
const UUID_V7 = /^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;
const ANTERIOR = '01900000-0000-7000-8000-000000000001';

const CASOS = [
  {
    tipo: 'ajuste',
    pantalla: Ajustes,
    ruta: 'ajustes',
    campo: 'ajusteId',
    permiso: 'inv.ajuste.solicitar',
    abrir: 'Solicitar ajuste',
    agregar: 'Agregar línea',
    folio: 'AJ-0009',
  },
  {
    tipo: 'traspaso',
    pantalla: Traspasos,
    ruta: 'traspasos',
    campo: 'traspasoId',
    permiso: 'inv.traspaso.solicitar',
    abrir: 'Solicitar traspaso',
    agregar: 'Agregar producto',
    folio: 'TR-0009',
  },
] as const;

const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement | null;
const en = (s: string) => panel()?.querySelector(s) as HTMLButtonElement | null;
const enviar = () => en('button[type="submit"]') as HTMLButtonElement;
const diario = () => JSON.parse(localStorage.getItem(DIARIO) ?? '[]') as Record<string, unknown>[];
const anotada = (tipo: string, latido: number, usuarioId: string) =>
  localStorage.setItem(
    DIARIO,
    JSON.stringify([
      { usuarioId, clave: 'clave-1', dueno: 'otra-carga', latido, tipo, solicitudId: ANTERIOR },
    ]),
  );

for (const c of CASOS) {
  describe(`Solicitud de ${c.tipo} que no se duplica (IT-174, H2; SPEC-INV-002 §5.1; L27)`, () => {
    const URL = `${INV}/${c.ruta}`;
    // Los traspasos de esta pantalla son entre almacenes de la sucursal (destino=almacen).
    const LISTA = `${URL}?pagina=1&tamano=50${c.ruta === 'traspasos' ? '&destino=almacen' : ''}`;
    let restaurar: () => void;
    beforeEach(() => (restaurar = simularMedidasDeTabla()));
    afterEach(() => {
      vi.restoreAllMocks();
      limpiar();
      restaurar();
    });

    async function montar(antes: (usuario: string) => void = () => undefined) {
      const ctl = configurar();
      await conSesion(
        ctl,
        permisos(c.permiso, 'inv.existencia.consultar', 'cat.producto.consultar'),
      );
      antes(TestBed.inject(SesionServicio).usuario() as string);
      const f = TestBed.createComponent<unknown>(c.pantalla);
      f.detectChanges();
      responderAlmacenes(ctl);
      ctl.expectOne(LISTA).flush(pagina([]));
      const esperar = () => asentar(f);
      await esperar();
      const avisado = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
      return { ctl, esperar, avisado, el: f.nativeElement as HTMLElement };
    }
    type Montado = Awaited<ReturnType<typeof montar>>;

    async function abrir(m: Montado) {
      boton(m.el, c.abrir)?.click();
      await m.esperar();
      m.ctl
        .match((r) => r.url === `${API}/core/catalogos/motivos`)
        .forEach((r) => r.flush(pagina([MOTIVO_A], 200)));
      await m.esperar();
    }

    async function llenar(m: Montado) {
      const p = panel() as HTMLElement;
      if (c.tipo === 'ajuste') {
        await elegirOpcion(m.esperar, p, 'Almacén', 'AL1');
        await elegirOpcion(m.esperar, p, 'Motivo', 'Motivo de prueba uno');
      } else {
        await elegirOpcion(m.esperar, p, 'Almacén de origen', 'AL1');
        await elegirOpcion(m.esperar, p, 'Almacén de destino', 'AL2');
      }
      escribir(p.querySelector('app-selector-concepto ui-busqueda input'), 'COD');
      await new Promise((r) => setTimeout(r, 400));
      await m.esperar();
      m.ctl
        .match(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`)
        .forEach((r) => r.flush(pagina([CONCEPTO_A], 20)));
      await m.esperar();
      await elegirOpcion(
        m.esperar,
        p.querySelector('app-selector-concepto') as HTMLElement,
        'Producto',
        'COD-001',
      );
      escribir(campoPorEtiqueta(p, 'Cantidad'), '2');
      boton(p, c.agregar)?.click();
      await m.esperar();
      m.ctl.match(`${API}/cat/conceptos/c-1`).forEach((r) => r.flush(CONCEPTO_A));
      await m.esperar();
    }

    async function mandar(m: Montado) {
      enviar().click();
      await m.esperar();
      return m.ctl.expectOne({ url: URL, method: 'POST' });
    }

    async function perdida() {
      const m = await montar();
      await abrir(m);
      await llenar(m);
      const q = await mandar(m);
      q.error(new ProgressEvent('error'));
      await m.esperar();
      return { m, q, id: (q.request.body as Record<string, string>)[c.campo] };
    }

    async function pulsar(m: Montado, selector: string) {
      en(selector)?.click();
      await m.esperar();
    }

    async function cerrarSinConfirmar(m: Montado) {
      boton(panel() as HTMLElement, 'Cancelar')?.click();
      await m.esperar();
      boton(document.querySelector('[role="alertdialog"]') as HTMLElement, 'Cerrar sin')?.click();
      await m.esperar();
      expect(panel()).toBeNull();
    }

    /**
     * Contesta lo que la prueba dejó sin respuesta. Lo que sigue en el aire se recuerda en la pestaña (IT-182) y estas
     * pruebas comparten pestaña y el identificador `ANTERIOR`: sin esto, la siguiente no sería una carga limpia.
     */
    async function soltarEnvio(m: Montado, q: ReturnType<Montado['ctl']['expectOne']>) {
      q.error(new ProgressEvent('error'));
      await m.esperar();
    }

    const consulta = (m: Montado, id: string) =>
      m.ctl.expectOne({ url: `${URL}/${id}`, method: 'GET' });
    const noExiste = { status: 404, statusText: 'x' };
    const yaRegistrado = [
      { codigo: `inv.${c.tipo}.ya_registrado` },
      { status: 409, statusText: 'x' },
    ] as const;

    it(`envía ${c.campo} (UUID v7) y el diario guarda solo identificadores`, async () => {
      const m = await montar();
      await abrir(m);
      await llenar(m);
      const q = await mandar(m);
      const id = (q.request.body as Record<string, string>)[c.campo];
      expect(id).toMatch(UUID_V7);
      expect(Object.keys(diario()[0]).sort()).toEqual(
        ['clave', 'dueno', 'latido', 'solicitudId', 'tipo', 'usuarioId'].sort(),
      );
      expect(diario()[0]).toMatchObject({ tipo: c.tipo, solicitudId: id });
      q.flush({ id, folio: c.folio });
      await m.esperar();
      expect(panel()).toBeNull();
      expect(diario()).toEqual([]);
      m.ctl.expectOne(LISTA).flush(pagina([]));
    });

    it('tras un rechazo conserva el identificador; si el rechazado es el identificador, usa otro', async () => {
      const m = await montar();
      await abrir(m);
      await llenar(m);
      const uno = await mandar(m);
      uno.flush({ codigo: 'x' }, { status: 422, statusText: 'x' });
      await m.esperar();
      const dos = await mandar(m);
      const id = (uno.request.body as Record<string, string>)[c.campo];
      expect((dos.request.body as Record<string, string>)[c.campo]).toBe(id);
      dos.flush(
        { codigo: 'core.datos_invalidos', detalle: [{ campo: c.campo, mensaje: 'Genere otro' }] },
        { status: 422, statusText: 'x' },
      );
      await m.esperar();
      const tres = await mandar(m);
      expect((tres.request.body as Record<string, string>)[c.campo]).not.toBe(id);
    });

    it('sin respuesta: consultar y estar registrado cierra sin reenviar y relee la lista', async () => {
      const { m, id } = await perdida();
      expect(await violacionesAxe(panel() as HTMLElement)).toEqual([]);
      await pulsar(m, '[data-consultar]');
      consulta(m, id).flush({ id, folio: c.folio });
      await m.esperar();
      expect(panel()).toBeNull();
      expect(m.avisado.mock.calls[0][0]).toContain(`sí quedó registrada con el folio ${c.folio}`);
      expect(diario()).toEqual([]);
      m.ctl.expectNone({ url: URL, method: 'POST' });
      m.ctl.expectOne(LISTA).flush(pagina([]));
    });

    it('404 y repetir: mismo identificador y clave; 409 ya_registrado cierra sin duplicar', async () => {
      const { m, q, id } = await perdida();
      await pulsar(m, '[data-consultar]');
      consulta(m, id).flush({ codigo: 'core.no_existe' }, noExiste);
      await m.esperar();
      expect(enviar().disabled).toBe(true);
      await pulsar(m, '[data-repetir]');
      const r = m.ctl.expectOne({ url: URL, method: 'POST' });
      expect(r.request.body).toEqual(q.request.body);
      expect(r.request.headers.get('Idempotency-Key')).toBe(
        q.request.headers.get('Idempotency-Key'),
      );
      r.flush(...yaRegistrado);
      await m.esperar();
      expect(panel()).toBeNull();
      expect(m.avisado.mock.calls[0][0]).toContain('ya estaba registrado y no se duplicó');
      expect(diario()).toEqual([]);
      m.ctl.expectNone({ url: URL, method: 'POST' });
      m.ctl.expectOne(LISTA).flush(pagina([]));
    });

    it('404 y corregir la captura: el siguiente envío lleva el mismo identificador', async () => {
      const { m, q, id } = await perdida();
      await pulsar(m, '[data-consultar]');
      consulta(m, id).flush({}, noExiste);
      await m.esperar();
      await pulsar(m, '[data-corregir]');
      const r = await mandar(m);
      expect((r.request.body as Record<string, string>)[c.campo]).toBe(id);
      expect(r.request.headers.get('Idempotency-Key')).not.toBe(
        q.request.headers.get('Idempotency-Key'),
      );
    });

    it('cerrar sin confirmar relee la lista, y al abrir otra se consulta la anterior antes de enviar', async () => {
      const { m, id } = await perdida();
      await cerrarSinConfirmar(m);
      m.ctl.expectOne(LISTA).flush(pagina([]));
      await abrir(m);
      expect(enviar().disabled).toBe(true);
      consulta(m, id).flush({ id, folio: c.folio });
      await m.esperar();
      expect(en('[data-ya-registrado]')?.textContent).toContain('sí quedó registrada');
      m.ctl.expectNone({ url: URL, method: 'POST' });
      expect(diario()).toEqual([]);
    });

    it('cerrar el panel sin enviar nada también relee la lista', async () => {
      const m = await montar();
      await abrir(m);
      boton(panel() as HTMLElement, 'Cancelar')?.click();
      await m.esperar();
      m.ctl.expectOne(LISTA).flush(pagina([]));
    });

    it('tras recargar consulta lo anotado y no reenvía; con 404 conserva ese identificador', async () => {
      const m = await montar((u) => anotada(c.tipo, Date.now() - 600_000, u));
      await abrir(m);
      consulta(m, ANTERIOR).flush({}, noExiste);
      await m.esperar();
      m.ctl.expectNone({ url: URL, method: 'POST' });
      expect(en('[data-anterior-no-registrado]')).not.toBeNull();
      await llenar(m);
      expect(enviar().disabled).toBe(true);
      await pulsar(m, '[data-confirmar-nueva]');
      const q = await mandar(m);
      expect((q.request.body as Record<string, string>)[c.campo]).toBe(ANTERIOR);
      // Quien solo solicita no ve un documento ajeno: 404 y luego 409 es «ya registrado».
      q.flush(...yaRegistrado);
      await m.esperar();
      expect(panel()).toBeNull();
      m.ctl.expectOne(LISTA).flush(pagina([]));
    });

    it('tras recargar, si no se puede consultar no sale otra hasta saberlo', async () => {
      const m = await montar((u) => anotada(c.tipo, Date.now() - 600_000, u));
      await abrir(m);
      consulta(m, ANTERIOR).error(new ProgressEvent('error'));
      await m.esperar();
      await llenar(m);
      expect(enviar().disabled).toBe(true);
      panel()
        ?.querySelector('form')
        ?.dispatchEvent(new Event('submit', { cancelable: true }));
      await m.esperar();
      m.ctl.expectNone({ url: URL, method: 'POST' });
      await pulsar(m, '[data-consultar-anterior]');
      consulta(m, ANTERIOR).flush({ id: ANTERIOR, folio: c.folio });
      await m.esperar();
      expect(enviar().disabled).toBe(false);
    });

    it('con otra pestaña enviando no se consulta ni se envía', async () => {
      const m = await montar((u) => anotada(c.tipo, Date.now(), u));
      await abrir(m);
      expect(en('[data-otra-pestana]')).not.toBeNull();
      expect(enviar().disabled).toBe(true);
      m.ctl.expectNone(`${URL}/${ANTERIOR}`);
      expect(diario()).toHaveLength(1);
    });

    async function cerrarDescartando(m: Montado) {
      boton(panel() as HTMLElement, 'Cancelar')?.click();
      await m.esperar();
      const d = document.querySelector('[role="alertdialog"]') as HTMLElement | null;
      if (d) boton(d, 'Salir y descartar')?.click();
      await m.esperar();
      expect(panel()).toBeNull();
      m.ctl.expectOne(LISTA).flush(pagina([]));
    }

    async function abrirYMandar(m: Montado) {
      await abrir(m);
      await llenar(m);
      const q = await mandar(m);
      return { q, id: (q.request.body as Record<string, string>)[c.campo] };
    }

    for (const [como, cuerpo, status] of [
      ['201', { id: 'x', folio: c.folio }, 201],
      ['409 ya_registrado', { codigo: `inv.${c.tipo}.ya_registrado` }, 409],
    ] as const) {
      it(`H2-2: tras recargar, 404 y cerrar sin enviar, el siguiente panel reutiliza el identificador; tras ${como}, otro`, async () => {
        const m = await montar((u) => anotada(c.tipo, Date.now() - 600_000, u));
        await abrir(m);
        consulta(m, ANTERIOR).flush({}, noExiste);
        await m.esperar();
        await cerrarDescartando(m);
        const uno = await abrirYMandar(m);
        expect(uno.id).toBe(ANTERIOR);
        uno.q.flush(cuerpo, { status, statusText: 'x' });
        await m.esperar();
        m.ctl.expectOne(LISTA).flush(pagina([]));
        expect((await abrirYMandar(m)).id).not.toBe(ANTERIOR);
      });
    }

    it('H2-2: 404 en el panel, corregir y cerrar: el siguiente panel lleva el mismo identificador', async () => {
      const { m, id } = await perdida();
      await pulsar(m, '[data-consultar]');
      consulta(m, id).flush({}, noExiste);
      await m.esperar();
      await pulsar(m, '[data-corregir]');
      await cerrarDescartando(m);
      expect((await abrirYMandar(m)).id).toBe(id);
    });

    it('H2-2: cerrar mientras se consulta lo anotado no pierde el identificador del 404', async () => {
      const m = await montar((u) => anotada(c.tipo, Date.now() - 600_000, u));
      await abrir(m);
      const q = consulta(m, ANTERIOR);
      await cerrarDescartando(m);
      q.flush({}, noExiste);
      await m.esperar();
      // La respuesta tardía no borra la anotación (IT-182): el panel nuevo vuelve a preguntar antes de dejar enviar.
      expect(diario()).toHaveLength(1);
      await abrir(m);
      consulta(m, ANTERIOR).flush({}, noExiste);
      await m.esperar();
      expect(diario()).toEqual([]);
      await llenar(m);
      expect(enviar().disabled).toBe(true);
      await pulsar(m, '[data-confirmar-nueva]');
      const r = await mandar(m);
      expect((r.request.body as Record<string, string>)[c.campo]).toBe(ANTERIOR);
      await soltarEnvio(m, r);
    });

    it('H2-2: el que otra pestaña dejó por reutilizar con el panel ya abierto es el que sale', async () => {
      const m = await montar();
      await abrir(m);
      await llenar(m);
      guardarPorReutilizar(TestBed.inject(SesionServicio).usuario() as string, c.tipo, ANTERIOR);
      const q = await mandar(m);
      expect((q.request.body as Record<string, string>)[c.campo]).toBe(ANTERIOR);
      await soltarEnvio(m, q);
    });

    it('H2-2: el panel abierto con un identificador por reutilizar lo conserva aunque otra pestaña ya lo haya usado', async () => {
      const m = await montar((u) => guardarPorReutilizar(u, c.tipo, ANTERIOR));
      await abrir(m);
      await llenar(m);
      soltarPorReutilizar(TestBed.inject(SesionServicio).usuario() as string, c.tipo, ANTERIOR);
      const q = await mandar(m);
      expect((q.request.body as Record<string, string>)[c.campo]).toBe(ANTERIOR);
      await soltarEnvio(m, q);
    });

    it('el identificador por reutilizar de otra persona o de otro tipo no se usa', async () => {
      const otro = c.tipo === 'ajuste' ? 'traspaso' : 'ajuste';
      const m = await montar((u) => {
        guardarPorReutilizar('otra-persona', c.tipo, ANTERIOR);
        guardarPorReutilizar(u, otro, ANTERIOR);
      });
      expect((await abrirYMandar(m)).id).not.toBe(ANTERIOR);
    });

    it('sin diario no se envía', async () => {
      const m = await montar();
      await abrir(m);
      await llenar(m);
      const original = Storage.prototype.setItem;
      vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, k, v) {
        if (k.startsWith(DIARIO)) throw new Error('lleno');
        original.call(this, k, v);
      });
      enviar().click();
      await m.esperar();
      m.ctl.expectNone({ url: URL, method: 'POST' });
      expect(en('[data-error]')?.textContent).toContain('No se envió nada');
    });

    it('al salir la sesión con el envío en el aire no se reenvía y lo anotado se conserva', async () => {
      const m = await montar();
      await abrir(m);
      await llenar(m);
      const q = await mandar(m);
      TestBed.inject(SesionServicio).cerrarLocal('usuario');
      await m.esperar();
      if (!q.cancelled) q.error(new ProgressEvent('error'));
      await m.esperar();
      expect(en('[data-por-confirmar]')).toBeNull();
      expect(diario()).toHaveLength(1);
      m.ctl.expectNone({ url: URL, method: 'POST' });
    });
  });
}
