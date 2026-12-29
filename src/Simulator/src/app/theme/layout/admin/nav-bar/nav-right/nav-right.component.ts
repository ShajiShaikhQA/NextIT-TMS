// angular import
import { Component } from '@angular/core';

// bootstrap import
import { NgbDropdownConfig } from '@ng-bootstrap/ng-bootstrap';

// project import
import { SharedModule } from 'src/app/theme/shared/shared.module';
import { LANGUAGES, Lang, TRANSLATION_FOLDER, currentLang, setLanguage } from 'src/app/core/i18n/i18n';

@Component({
  selector: 'app-nav-right',
  imports: [SharedModule],
  templateUrl: './nav-right.component.html',
  styleUrls: ['./nav-right.component.scss'],
  providers: [NgbDropdownConfig]
})
export class NavRightComponent {
  // Phase 1: username only (no password). Used for the audit trail.
  username = 'operator';

  protected readonly languages = LANGUAGES;
  protected readonly lang = currentLang();
  protected readonly folder = TRANSLATION_FOLDER;

  protected choose(code: Lang): void {
    if (code !== this.lang) setLanguage(code);
  }
}
