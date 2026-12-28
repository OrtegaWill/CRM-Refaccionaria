import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, conSesion, configurar, limpiar } from '../../../pruebas/aplicacion';
import { EstadoDeLicencia } from './estado-de-licencia';
import { Licencia } from './licencia';

const RUTA = `${API}/core/licencia`;
const COMPROBAR = `${RUTA}/comprobar`;
const ARCHIVO = 'documento-ficticio.firma-ficticia';

const derecho = (cambios: Record<string, unknown> = {}) => ({
  tipo: 'limite',
  codigo: 'pcs',
  alcance: { nivel: 'sucursal', id: 'suc-1' },
  valor: 5,
  usado: 3,
  modalidad: 'renta',
  desde: '2030-01-01',
  hasta: '2030-02-01',
  graciaDias: 0,
  estado: 'por_vencer',
  ...cambios,
});
const licencia = (cambios: Record<string, unknown> = {}) => ({
  estado: 'activa',
  numero: 7,
  organizacion: 'org-de-prueba',
  derechos: [derecho()],
  avisos: [{ codigo: 'licencia.derecho_por_vencer', mensaje: 'El derecho vence pronto.' }],
  reloj: {
    lectura: 'normal',
    fechaEfectiva: '2030-01-20',
    ultimaHoraConfiable: '2030-01-01T00:00:00Z',
    mayorHoraVista: null,
    diasOperados: 12,
    dudoso: false,
  },
  contacto: 'Escribe a https://ejemplo.invalid para renovar',
  ...cambios,
});
const comprobacion = {
  numero: 8,
  organizacion: 'org-de-prueba',
  emitidaEn: '2030-01-19T00:00:00Z',
  derechos: [derecho({ valor: null, usado: null, estado: 'vigente', hasta: null })],
  contacto: 'Contacto ficticio',
};

const TODOS = ['core.parametro.editar', 'core.modulo.habilitar'];

async function montar(permisos: string[] = TODOS, respuesta: unknown = licencia()) {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(
    ctl,
    permisos.map((permiso) => ({ permiso, limite: null })),
  );
  const f = TestBed.createComponent(Licencia);
  f.detectChanges();
  if (respuesta) ctl.expectOne(RUTA).flush(respuesta as object);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

type Montada = Awaited<ReturnType<typeof montar>>;

async function elegir({ f, el }: Montada) {
  const campo = el.querySelector('[data-archivo]') as HTMLInputElement;
  Object.defineProperty(campo, 'files', {
    configurable: true,
    value: [new File([ARCHIVO], 'licencia.lic')],
  });
  campo.dispatchEvent(new Event('change'));
  for (let i = 0; i < 4; i++) await asentar(f);
}

async function confirmarInstalacion({ f, el }: Montada) {
  boton(el, 'Confirmar e instalar')?.click();
  await asentar(f);
}

const texto = (el: HTMLElement, selector: string) =>
  el.querySelector(selector)?.textContent?.replace(/\s+/g, ' ').trim();
const avisos = () => TestBed.inject(EstadoDeLicencia).avisos();

describe('Licencia (IT-630; SPEC-SYN-004 §7 a §11)', () => {
  afterEach(limpiar);

  it('muestra estado, número, organización, derechos con uso y tope, avisos, reloj y contacto; axe limpio', async () => {
    const { ctl, el } = await montar();
    ctl.verify();
    expect(texto(el, '[data-estado]')).toBe('Activa');
    expect(texto(el, '[data-numero]')).toBe('7');
    expect(texto(el, '[data-organizacion]')).toBe('org-de-prueba');
    expect(texto(el, '[data-derecho="pcs"] [data-usado]')).toBe('3');
    expect(texto(el, '[data-derecho="pcs"] [data-tope]')).toBe('5');
    expect(texto(el, '[data-derecho="pcs"]')).toContain('Renta');
    expect(texto(el, '[data-derecho="pcs"]')).toContain('Por vencer');
    expect(texto(el, '[data-derecho="pcs"] [data-hasta]')).toBe('2030-02-01');
    expect(texto(el, '[data-aviso]')).toContain('El derecho vence pronto.');
    expect(texto(el, '[data-reloj]')).toContain('2030-01-20');
    expect(texto(el, '[data-reloj]')).toContain('12');
    expect(avisos()).toHaveLength(1);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('§11: el contacto es texto plano, sin enlaces', async () => {
    const { el } = await montar();
    expect(texto(el, '[data-contacto]')).toContain('https://ejemplo.invalid');
    expect(el.querySelector('a')).toBeNull();
  });

  it('un usado nulo se muestra como sin dato, nunca 0', async () => {
    const { el } = await montar(TODOS, licencia({ derechos: [derecho({ usado: null })] }));
    expect(texto(el, '[data-derecho="pcs"] [data-usado]')).toBe('Sin dato');
  });

  it('instalación sin licencia: lo dice y no inventa número', async () => {
    const { el } = await montar(
      TODOS,
      licencia({ estado: 'sin_licencia', numero: null, derechos: [], avisos: [], contacto: null }),
    );
    expect(texto(el, '[data-estado]')).toBe('Sin licencia');
    expect(texto(el, '[data-numero]')).toBe('Sin dato');
    expect(el.querySelector('[data-sin-derechos]')).not.toBeNull();
  });

  it('sin core.parametro.editar no pide la licencia', async () => {
    const { ctl, el } = await montar(['core.modulo.habilitar'], null);
    ctl.expectNone(RUTA);
    expect(el.textContent).toContain('No tienes permiso');
    expect(el.querySelector('[data-archivo]')).toBeNull();
  });

  it('sin core.modulo.habilitar no ofrece cargar un archivo', async () => {
    const { el } = await montar(['core.parametro.editar']);
    expect(el.querySelector('[data-estado]')).not.toBeNull();
    expect(el.querySelector('input[type="file"]')).toBeNull();
    expect(el.textContent).not.toContain('Cargar un archivo');
  });

  it('cargar: primero comprueba y muestra; solo al confirmar instala el mismo texto', async () => {
    const m = await montar();
    await elegir(m);
    const c = m.ctl.expectOne(COMPROBAR);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toBe(ARCHIVO);
    m.ctl.expectNone((r) => r.method === 'POST' && r.url === RUTA);
    c.flush(comprobacion);
    await asentar(m.f);
    m.ctl.expectNone((r) => r.method === 'POST' && r.url === RUTA);
    expect(texto(m.el, '[data-propuesta]')).toContain('Licencia número 8');
    expect(texto(m.el, '[data-derecho-propuesto]')).toContain('Sin tope');
    expect(texto(m.el, '[data-numero]')).toBe('7');
    expect(await violacionesAxe(m.el)).toEqual([]);

    await confirmarInstalacion(m);
    const i = m.ctl.expectOne(RUTA);
    expect(i.request.method).toBe('POST');
    expect(i.request.body).toBe(ARCHIVO);
    i.flush(licencia({ numero: 8, avisos: [] }));
    await asentar(m.f);
    expect(texto(m.el, '[data-numero]')).toBe('8');
    expect(m.el.querySelector('[data-propuesta]')).toBeNull();
    // La franja deja de tener los avisos anteriores.
    expect(avisos()).toEqual([]);
  });

  it('cancelar la propuesta no instala', async () => {
    const m = await montar();
    await elegir(m);
    m.ctl.expectOne(COMPROBAR).flush(comprobacion);
    await asentar(m.f);
    boton(m.el, 'Cancelar')?.click();
    await asentar(m.f);
    expect(m.el.querySelector('[data-propuesta]')).toBeNull();
    m.ctl.expectNone(RUTA);
  });

  for (const [estado, codigo, mensaje] of [
    [422, 'core.licencia.no_valida', 'El archivo de licencia no es válido'],
    [409, 'core.licencia.numero_anterior', 'el número solo sube'],
  ] as const) {
    const rechazo = { codigo, detalle: [{ campo: 'archivo', mensaje: 'Explicación ficticia.' }] };

    for (const paso of ['comprobar', 'instalar'] as const) {
      it(`${estado} ${codigo} al ${paso}: se explica y lo mostrado no cambia`, async () => {
        const m = await montar();
        await elegir(m);
        const c = m.ctl.expectOne(COMPROBAR);
        if (paso === 'comprobar') {
          c.flush(rechazo, { status: estado, statusText: 'x' });
        } else {
          c.flush(comprobacion);
          await asentar(m.f);
          await confirmarInstalacion(m);
          m.ctl.expectOne(RUTA).flush(rechazo, { status: estado, statusText: 'x' });
        }
        await asentar(m.f);
        expect(texto(m.el, '[data-error-carga]')).toContain(mensaje);
        expect(texto(m.el, '[data-explicacion]')).toBe('Explicación ficticia.');
        expect(m.el.querySelector('[data-propuesta]')).toBeNull();
        expect(texto(m.el, '[data-numero]')).toBe('7');
        expect(texto(m.el, '[data-derecho="pcs"] [data-tope]')).toBe('5');
        expect(avisos()).toHaveLength(1);
        m.ctl.verify();
      });
    }
  }

  it('una respuesta perdida al instalar conserva la propuesta y se repite igual', async () => {
    const m = await montar();
    await elegir(m);
    m.ctl.expectOne(COMPROBAR).flush(comprobacion);
    await asentar(m.f);
    await confirmarInstalacion(m);
    m.ctl.expectOne(RUTA).error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(texto(m.el, '[data-error-carga]')).toContain('No se supo');
    expect(texto(m.el, '[data-numero]')).toBe('7');
    await confirmarInstalacion(m);
    const repetida = m.ctl.expectOne(RUTA);
    expect(repetida.request.body).toBe(ARCHIVO);
    repetida.flush(licencia({ numero: 8 }));
    await asentar(m.f);
    expect(texto(m.el, '[data-numero]')).toBe('8');
  });

  // IT-1059 (DEC-330 punto 6): en la propuesta la acción segura es la predeterminada y Esc la descarta.
  async function conPropuesta() {
    const m = await montar();
    await elegir(m);
    m.ctl.expectOne(COMPROBAR).flush(comprobacion);
    for (let i = 0; i < 2; i++) await asentar(m.f);
    return m;
  }

  it('L1: al aparecer la propuesta el foco queda en «Cancelar», no en «Confirmar e instalar»', async () => {
    const m = await conPropuesta();
    expect(document.activeElement).toBe(boton(m.el, 'Cancelar'));
    expect(document.activeElement).not.toBe(boton(m.el, 'Confirmar e instalar'));
  });

  it('L2: Enter sobre «Cancelar» (el enfocado) descarta la propuesta y no instala', async () => {
    const m = await conPropuesta();
    // jsdom no simula Enter sobre un botón nativo: equivale a su clic.
    (document.activeElement as HTMLButtonElement).click();
    await asentar(m.f);
    expect(m.el.querySelector('[data-propuesta]')).toBeNull();
    m.ctl.expectNone((r) => r.method === 'POST' && r.url === RUTA);
  });

  it('L3: Esc con la propuesta a la vista la descarta sin instalar y el foco vuelve al archivo', async () => {
    const m = await conPropuesta();
    (document.activeElement as HTMLElement).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }),
    );
    for (let i = 0; i < 2; i++) await asentar(m.f);
    expect(m.el.querySelector('[data-propuesta]')).toBeNull();
    m.ctl.expectNone((r) => r.method === 'POST' && r.url === RUTA);
    expect(document.activeElement).toBe(m.el.querySelector('[data-archivo]'));
  });

  it('L3: Esc con el foco en «Confirmar e instalar» también descarta, sin instalar', async () => {
    const m = await conPropuesta();
    boton(m.el, 'Confirmar e instalar')!.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }),
    );
    for (let i = 0; i < 2; i++) await asentar(m.f);
    expect(m.el.querySelector('[data-propuesta]')).toBeNull();
    m.ctl.expectNone((r) => r.method === 'POST' && r.url === RUTA);
  });

  it('L4: «Confirmar e instalar» sigue instalando con un solo POST', async () => {
    const m = await conPropuesta();
    await confirmarInstalacion(m);
    const i = m.ctl.expectOne(RUTA);
    expect(i.request.method).toBe('POST');
    i.flush(licencia({ numero: 8, avisos: [] }));
    await asentar(m.f);
    m.ctl.expectNone(RUTA);
    expect(texto(m.el, '[data-numero]')).toBe('8');
  });
});
