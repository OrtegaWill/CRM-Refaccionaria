import { Dialog } from '@angular/cdk/dialog';
import { TestBed } from '@angular/core/testing';
import { AtajosServicio, TECLAS_RESERVADAS, normalizarTecla } from './atajos.servicio';

function pulsar(tecla: string, init: KeyboardEventInit = {}): KeyboardEvent {
  const e = new KeyboardEvent('keydown', { key: tecla, bubbles: true, cancelable: true, ...init });
  document.body.dispatchEvent(e);
  return e;
}

describe('AtajosServicio (IT-012, criterio 5; diseno-interfaz.md §7)', () => {
  let atajos: AtajosServicio;
  let dialogosAbiertos: unknown[];
  const bajas: (() => void)[] = [];
  const registrar = (...a: Parameters<AtajosServicio['registrar']>) => {
    const baja = atajos.registrar(...a);
    bajas.push(baja);
    return baja;
  };

  beforeEach(() => {
    dialogosAbiertos = [];
    TestBed.configureTestingModule({
      providers: [
        {
          provide: Dialog,
          useValue: {
            get openDialogs() {
              return dialogosAbiertos;
            },
          },
        },
      ],
    });
    atajos = TestBed.inject(AtajosServicio);
  });
  afterEach(() => {
    bajas.splice(0).forEach((b) => b());
    atajos.suspender(false);
  });

  const casos: [string, string, KeyboardEventInit][] = [
    ['F2', 'F2', {}],
    ['F3', 'F3', {}],
    ['F4', 'F4', {}],
    ['F8', 'F8', {}],
    ['F9', 'F9', {}],
    ['Esc', 'Escape', {}],
    ['Ctrl K', 'k', { ctrlKey: true }],
  ];
  for (const [nombre, tecla, init] of casos) {
    it(`${nombre}: ejecuta su acción y cancela la del navegador`, () => {
      const accion = vi.fn();
      registrar({ tecla: nombre === 'Ctrl K' ? 'Ctrl+K' : tecla, alcance: 'global', accion });
      const e = pulsar(tecla, init);
      expect(accion).toHaveBeenCalledOnce();
      expect(e.defaultPrevented).toBe(true);
    });
  }

  it('Ctrl K con la K en mayúscula (bloq mayús o Shift sin pulsar) también es Ctrl+K', () => {
    const accion = vi.fn();
    registrar({ tecla: 'ctrl+k', alcance: 'global', accion });
    pulsar('K', { ctrlKey: true });
    expect(accion).toHaveBeenCalledOnce();
  });

  it('exige los mismos modificadores: F9 con Ctrl o con Alt no es F9', () => {
    const accion = vi.fn();
    registrar({ tecla: 'F9', alcance: 'global', accion });
    expect(pulsar('F9', { ctrlKey: true }).defaultPrevented).toBe(false);
    expect(pulsar('F9', { altKey: true }).defaultPrevented).toBe(false);
    expect(accion).not.toHaveBeenCalled();
  });

  describe('teclas reservadas', () => {
    for (const tecla of ['F1', 'F5', 'F6', 'F7', 'F10', 'F11', 'F12']) {
      it(`${tecla} no se puede registrar y nunca se cancela`, () => {
        expect(TECLAS_RESERVADAS).toContain(tecla);
        expect(() =>
          atajos.registrar({ tecla, alcance: 'global', accion: () => undefined }),
        ).toThrow(/reservada/);
        const e = pulsar(tecla);
        expect(e.defaultPrevented).toBe(false);
      });
    }
    it('tampoco con modificadores en el registro (Ctrl+F5 no es F5, pero F5 se vigila sola)', () => {
      expect(() =>
        atajos.registrar({ tecla: 'f5', alcance: 'pantalla', accion: () => undefined }),
      ).toThrow();
    });
  });

  describe('alcances', () => {
    it('la pantalla manda sobre lo global y, al darse de baja, vuelve el global', () => {
      const global = vi.fn();
      const pantalla = vi.fn();
      registrar({ tecla: 'F2', alcance: 'global', accion: global });
      const baja = registrar({ tecla: 'F2', alcance: 'pantalla', accion: pantalla });
      pulsar('F2');
      expect(pantalla).toHaveBeenCalledOnce();
      expect(global).not.toHaveBeenCalled();
      baja();
      pulsar('F2');
      expect(global).toHaveBeenCalledOnce();
    });

    it('con un diálogo abierto, el atajo de diálogo tiene prioridad y los demás se callan', () => {
      const global = vi.fn();
      const pantalla = vi.fn();
      const dialogo = vi.fn();
      registrar({ tecla: 'F9', alcance: 'global', accion: global });
      registrar({ tecla: 'F9', alcance: 'pantalla', accion: pantalla });
      registrar({ tecla: 'F9', alcance: 'dialogo', accion: dialogo });
      dialogosAbiertos = [{}];
      pulsar('F9');
      expect(dialogo).toHaveBeenCalledOnce();
      expect(global).not.toHaveBeenCalled();
      expect(pantalla).not.toHaveBeenCalled();
    });

    it('con un diálogo abierto y sin atajo de diálogo, el global no corre y el navegador conserva su tecla', () => {
      const global = vi.fn();
      registrar({ tecla: 'F3', alcance: 'global', accion: global });
      dialogosAbiertos = [{}];
      const e = pulsar('F3');
      expect(global).not.toHaveBeenCalled();
      expect(e.defaultPrevented).toBe(false);
    });

    it('un atajo de diálogo no corre sin diálogo abierto', () => {
      const dialogo = vi.fn();
      registrar({ tecla: 'Escape', alcance: 'dialogo', accion: dialogo });
      pulsar('Escape');
      expect(dialogo).not.toHaveBeenCalled();
    });

    it('en el mismo alcance gana el último registrado', () => {
      const a = vi.fn();
      const b = vi.fn();
      registrar({ tecla: 'F4', alcance: 'pantalla', accion: a });
      registrar({ tecla: 'F4', alcance: 'pantalla', accion: b });
      pulsar('F4');
      expect(b).toHaveBeenCalledOnce();
      expect(a).not.toHaveBeenCalled();
    });

    it('una acción que devuelve false deja pasar el evento al siguiente y al navegador', () => {
      const global = vi.fn();
      registrar({ tecla: 'F4', alcance: 'global', accion: global });
      registrar({ tecla: 'F4', alcance: 'pantalla', accion: () => false });
      pulsar('F4');
      expect(global).toHaveBeenCalledOnce();
      const solo = TestBed.inject(AtajosServicio);
      expect(solo).toBe(atajos);
    });
  });

  it('una tecla mantenida no repite la acción (un F9 de más cobraría dos veces)', () => {
    const accion = vi.fn();
    registrar({ tecla: 'F9', alcance: 'global', accion });
    pulsar('F9');
    const repetida = pulsar('F9', { repeat: true });
    expect(accion).toHaveBeenCalledOnce();
    expect(repetida.defaultPrevented).toBe(true);
  });

  it('suspendido (pantalla bloqueada) no atiende nada', () => {
    const accion = vi.fn();
    registrar({ tecla: 'F2', alcance: 'global', accion });
    atajos.suspender(true);
    expect(pulsar('F2').defaultPrevented).toBe(false);
    expect(accion).not.toHaveBeenCalled();
  });

  it('un evento ya cancelado por quien lo recibió antes (o en composición de texto) se respeta', () => {
    const accion = vi.fn();
    registrar({ tecla: 'F2', alcance: 'global', accion });
    pulsar('F2', { isComposing: true });
    expect(accion).not.toHaveBeenCalled();
  });

  it('los atajos con descripción alimentan la barra de estado y desaparecen al darse de baja', () => {
    expect(atajos.visibles()).toEqual([]);
    const baja = registrar({
      tecla: 'Ctrl+K',
      alcance: 'global',
      descripcion: 'Comandos',
      accion: () => undefined,
    });
    registrar({ tecla: 'F9', alcance: 'pantalla', accion: () => undefined });
    expect(atajos.visibles()).toEqual([{ tecla: 'Ctrl K', descripcion: 'Comandos' }]);
    baja();
    expect(atajos.visibles()).toEqual([]);
  });

  it('normalizarTecla unifica mayúsculas y orden de modificadores', () => {
    expect(normalizarTecla('shift+ctrl+k')).toBe('Ctrl+Shift+K');
    expect(normalizarTecla('f9')).toBe('F9');
  });
});
