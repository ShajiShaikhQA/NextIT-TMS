import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';

import { AccessGroup } from 'src/app/core/models/access';
import { AccessService } from 'src/app/core/services/access.service';
import { UserStore } from 'src/app/core/services/user-store.service';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';

@Component({
  selector: 'app-group-form',
  imports: [FormsModule, TranslatePipe],
  templateUrl: './group-form.html'
})
export class GroupForm implements OnInit {
  protected readonly modal = inject(NgbActiveModal);
  protected readonly access = inject(AccessService);
  protected readonly users = inject(UserStore);

  /** Set by the opener; empty for a new group. */
  group?: AccessGroup;

  protected readonly g = signal<AccessGroup>({ id: '', name: '', timeZoneId: 'tz-office', allDoors: true, doorIds: [], allUsers: true, userIds: [] });
  protected readonly search = signal('');
  protected readonly matches = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.users
      .users()
      .filter((u) => !q || u.name.toLowerCase().includes(q) || u.userId.includes(q))
      .slice(0, 100);
  });
  protected submitted = false;

  ngOnInit(): void {
    if (this.group) this.g.set({ ...this.group, doorIds: [...this.group.doorIds], userIds: [...this.group.userIds] });
  }

  protected patch(c: Partial<AccessGroup>): void {
    this.g.set({ ...this.g(), ...c });
  }

  protected toggle(list: 'doorIds' | 'userIds', id: string): void {
    const set = new Set(this.g()[list]);
    if (set.has(id)) set.delete(id);
    else set.add(id);
    this.patch({ [list]: [...set] });
  }

  protected save(): void {
    this.submitted = true;
    if (!this.g().name.trim()) return;
    this.access.saveGroup({ ...this.g(), name: this.g().name.trim(), id: this.g().id || crypto.randomUUID() });
    this.modal.close(true);
  }
}
