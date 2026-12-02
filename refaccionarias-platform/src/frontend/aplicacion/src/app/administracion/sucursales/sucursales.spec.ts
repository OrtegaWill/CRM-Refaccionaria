import { TestBed } from '@angular/core/testing';
import { Sucursal } from '@nucleo/administracion';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  PERMISOS_DE_ADMINISTRACION,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { Sucursales } from './sucursales';

const LISTA = `${API}/core/sucursales`;
const CEN: Sucursal = {
  id: 's-1',
  empresaId: 'e-1',
  codigo: 'CEN',
  nombre: 'Centro',
  estado: 'activa',
  version: 2,
};
const NOR: Sucursal = {
  id: 's-2',
  empresaId: 'e-1',
  codigo: 'NOR',
  nombre: 'Norte',
  estado: 'suspendida',
  version: 4,
};
const BAJ: Sucursal = {
  id: 's-3',
  empresaId: 'e-1',
  codigo: 'VIE',
  nombre: 'Vieja',
  estado: 'baja',
  version: 7,
};
const EMPRESA = {
  id: 'e-1',
  organizacionId: 'o-1',
  razonSocial: 'Empresa de Prueba SA',
  identificadorFiscal: 'XAXX010101000',
  moneda: 'MXN',
  zonaHoraria: 'America/Mexico_City',
  preciosConImpuesto: true,
  activo: true,
  version: 6,
};

async function montar(permisos = PERMISOS_DE_ADMINISTRACION) {
  const ctl = configurar();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Sucursales);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
async function conLista() {
  const m = await montar();
  m.ctl
    .expectOne(`${LISTA}?pagina=1&tamano=50`)
    .flush({ datos: [CEN, NOR, BAJ], pagina: 1, tamano: 50, total: 3 });
  await asentar(m.f);
  return m;
}
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement;
const accion = (n: string) => panel().querySelector(`[data-accion="${n}"]`) as HTMLElement;
const confirmarCon = (texto: string) =>
  Array.from(dialogo().querySelectorAll('button'))
    .find((b) => b.textContent?.trim() === texto)
    ?.click();

describe('Sucursales y empresa (IT-016, alcance 4; SPEC-CORE-001 §11)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las sucursales con su estado y ?pagina=1&tamano=50', async () => {
    const { el } = await conLista();
    expect(el.textContent).toContain('Suspendida');
    expect(el.textContent).toContain('De baja');
    expect(el.querySelector('[data-resumen]')?.textContent).toContain('3 sucursales');
  });

  it('sin core.sucursal.administrar no pide nada', async () => {
    const { f, ctl, el } = await montar([{ permiso: 'core.rol.administrar', limite: null }]);
    await asentar(f);
    ctl.expectNone((r) => r.url.startsWith(LISTA));
    expect(el.textContent).toContain('No tienes permiso');
  });

  it('alta: POST con código y nombre', async () => {
    const m = await conLista();
    boton(m.el, 'Nueva sucursal')?.click();
    await asentar(m.f);
    boton(panel(), 'Crear sucursal')?.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.method === 'POST');
    expect(panel().textContent).toContain('Escribe el código de la sucursal.');
    escribir(campoPorEtiqueta(panel(), 'Código'), 'SUR');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Sur');
    await asentar(m.f);
    boton(panel(), 'Crear sucursal')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ codigo: 'SUR', nombre: 'Sur' });
    q.flush({ ...CEN, id: 's-9' }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50`)
      .flush({ datos: [CEN], pagina: 1, tamano: 50, total: 1 });
  });

  it('edición: el código no se edita; PUT solo con nombre y version', async () => {
    const m = await conLista();
    boton(m.el, 'Abrir la sucursal CEN')?.click();
    await asentar(m.f);
    expect(campoPorEtiqueta(panel(), 'Código')?.disabled).toBe(true);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Centro 2');
    await asentar(m.f);
    boton(panel(), 'Guardar nombre')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${LISTA}/s-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ nombre: 'Centro 2', version: 2 });
  });

  it('criterio 5: 409 de versión ofrece recargar (lee la lista, no reenvía) y la siguiente edición usa la versión nueva', async () => {
    const m = await conLista();
    boton(m.el, 'Abrir la sucursal CEN')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Mío');
    await asentar(m.f);
    boton(panel(), 'Guardar nombre')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}/s-1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectNone(`${LISTA}/s-1`);
    boton(panel(), 'Recargar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=200`).flush({
      datos: [{ ...CEN, nombre: 'Del otro', version: 8 }],
      pagina: 1,
      tamano: 200,
      total: 1,
    });
    await asentar(m.f);
    expect(campoPorEtiqueta(panel(), 'Nombre')?.value).toBe('Del otro');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Acordado');
    await asentar(m.f);
    boton(panel(), 'Guardar nombre')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${LISTA}/s-1`).request.body).toEqual({
      nombre: 'Acordado',
      version: 8,
    });
  });

  describe('suspender, reactivar y baja (criterio 4)', () => {
    it('suspender: cancelar no llama al servidor; confirmar manda POST /suspender', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal CEN')?.click();
      await asentar(m.f);
      accion('suspender').click();
      await asentar(m.f);
      boton(dialogo(), 'Cancelar')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'POST');
      accion('suspender').click();
      await asentar(m.f);
      confirmarCon('Suspender');
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/s-1/suspender`);
      expect(q.request.method).toBe('POST');
      q.flush({ ...CEN, estado: 'suspendida', version: 3 });
      await asentar(m.f);
      expect(accion('reactivar')).not.toBeNull();
    });

    it('reactivar una suspendida: confirma y manda POST /reactivar', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal NOR')?.click();
      await asentar(m.f);
      accion('reactivar').click();
      await asentar(m.f);
      confirmarCon('Reactivar');
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/s-2/reactivar`).flush({ ...NOR, estado: 'activa', version: 5 });
    });

    it('baja: confirmación reforzada (hay que escribir el código); cancelar o un código mal escrito no llaman al servidor', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal CEN')?.click();
      await asentar(m.f);
      accion('baja').click();
      await asentar(m.f);
      expect(dialogo().textContent).toContain('es definitiva');
      const dar = () =>
        Array.from(dialogo().querySelectorAll('button')).find(
          (b) => b.textContent?.trim() === 'Dar de baja',
        ) as HTMLButtonElement;
      expect(dar().disabled).toBe(true);
      escribir(campoPorEtiqueta(dialogo(), 'Escribe «CEN»'), 'cen ');
      await asentar(m.f);
      expect(dar().disabled).toBe(true);
      boton(dialogo(), 'Cancelar')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'POST');

      accion('baja').click();
      await asentar(m.f);
      escribir(campoPorEtiqueta(dialogo(), 'Escribe «CEN»'), 'CEN');
      await asentar(m.f);
      expect(dar().disabled).toBe(false);
      dar().click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/s-1/baja`);
      expect(q.request.method).toBe('POST');
      q.flush({ ...CEN, estado: 'baja', version: 3 });
      await asentar(m.f);
      // De baja es de solo consulta: ya no hay acciones ni edición.
      expect(panel().querySelector('[data-solo-lectura]')).not.toBeNull();
      expect(accion('baja')).toBeNull();
      expect(boton(panel(), 'Guardar nombre')).toBeNull();
    });

    it('una sucursal de baja se abre solo para consulta', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal VIE')?.click();
      await asentar(m.f);
      expect(panel().querySelector('[data-solo-lectura]')).not.toBeNull();
      expect(accion('baja')).toBeNull();
    });

    it('422 es_la_de_la_sesion se explica sin detalles internos', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal CEN')?.click();
      await asentar(m.f);
      accion('suspender').click();
      await asentar(m.f);
      confirmarCon('Suspender');
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/s-1/suspender`)
        .flush(
          { codigo: 'core.sucursal.es_la_de_la_sesion', mensaje: 'interno' },
          { status: 422, statusText: 'x' },
        );
      await asentar(m.f);
      expect(panel().querySelector('[data-error]')?.textContent).toContain(
        'en la que estás trabajando',
      );
      expect(panel().textContent).not.toContain('interno');
    });
  });

  describe('empresa y organización', () => {
    async function conEmpresa() {
      const m = await conLista();
      document.querySelector<HTMLElement>('[role="tab"]:not([aria-selected="true"])')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/core/empresas`)
        .flush({ datos: [EMPRESA], pagina: 1, tamano: 50, total: 1 });
      m.ctl
        .expectOne(`${API}/core/organizacion`)
        .flush({ id: 'o-1', nombre: 'Grupo de Prueba', activo: true, version: 1 });
      await asentar(m.f);
      return m;
    }

    it('muestra la empresa propia y la organización (solo consulta, sin controles de edición para ella)', async () => {
      const m = await conEmpresa();
      expect(campoPorEtiqueta(m.el, 'Razón social')?.value).toBe('Empresa de Prueba SA');
      expect(m.el.querySelector('[data-organizacion]')?.textContent).toContain('Grupo de Prueba');
      expect(m.el.querySelector('[data-organizacion] input')).toBeNull();
    });

    it('guardar manda PUT /empresas/{id} con todos los datos y la versión; después usa la nueva', async () => {
      const m = await conEmpresa();
      expect(boton(m.el, 'Guardar empresa')?.disabled).toBe(true);
      escribir(campoPorEtiqueta(m.el, 'Razón social'), 'Empresa de Prueba SA de CV');
      await asentar(m.f);
      boton(m.el, 'Guardar empresa')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${API}/core/empresas/e-1`);
      expect(q.request.method).toBe('PUT');
      expect(q.request.body).toEqual({
        razonSocial: 'Empresa de Prueba SA de CV',
        identificadorFiscal: 'XAXX010101000',
        moneda: 'MXN',
        zonaHoraria: 'America/Mexico_City',
        preciosConImpuesto: true,
        version: 6,
      });
      q.flush({ ...EMPRESA, razonSocial: 'Empresa de Prueba SA de CV', version: 7 });
      await asentar(m.f);
      escribir(campoPorEtiqueta(m.el, 'Moneda'), 'USD');
      await asentar(m.f);
      boton(m.el, 'Guardar empresa')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${API}/core/empresas/e-1`).request.body.version).toBe(7);
    });

    it('criterio 5: 409 de versión ofrece recargar y recargar solo lee', async () => {
      const m = await conEmpresa();
      escribir(campoPorEtiqueta(m.el, 'Moneda'), 'USD');
      await asentar(m.f);
      boton(m.el, 'Guardar empresa')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/core/empresas/e-1`)
        .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'PUT');
      boton(m.el, 'Recargar')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${API}/core/empresas`).request.method).toBe('GET');
      m.ctl.expectOne(`${API}/core/organizacion`);
    });

    it('422 de identificador fiscal repetido se explica', async () => {
      const m = await conEmpresa();
      escribir(campoPorEtiqueta(m.el, 'Identificador fiscal'), 'OTRO');
      await asentar(m.f);
      boton(m.el, 'Guardar empresa')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/core/empresas/e-1`)
        .flush(
          { codigo: 'core.empresa.identificador_fiscal_repetido' },
          { status: 422, statusText: 'x' },
        );
      await asentar(m.f);
      expect(m.el.querySelector('[data-error]')?.textContent).toContain('identificador fiscal');
    });

    it('axe sin violaciones en la pestaña de empresa', async () => {
      const m = await conEmpresa();
      expect(await violacionesAxe(m.el)).toEqual([]);
    });
  });

  it('criterio 7: axe sin violaciones en la lista, el panel y la confirmación reforzada; Alt+N abre el alta', async () => {
    const m = await conLista();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Abrir la sucursal CEN')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(panel())).toEqual([]);
    accion('baja').click();
    await asentar(m.f);
    expect(await violacionesAxe(dialogo())).toEqual([]);
    boton(dialogo(), 'Cancelar')?.click();
    await asentar(m.f);
    document.querySelector<HTMLElement>('.ui-panel-lateral [aria-label="Cerrar"]')?.click();
    await asentar(m.f);
    document.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'n', altKey: true, bubbles: true, cancelable: true }),
    );
    await asentar(m.f);
    expect(panel()?.textContent).toContain('Crear sucursal');
  });
});
