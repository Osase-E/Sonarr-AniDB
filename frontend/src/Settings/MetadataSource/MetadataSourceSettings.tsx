import React, { useCallback } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { inputTypes, kinds } from 'Helpers/Props';
import settingsStyles from 'Settings/Settings.module.css';
import SettingsPage from 'Settings/SettingsPage';
import { InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';
import TheTvdb from './TheTvdb';
import {
  MetadataSourceSettingsModel,
  useManageMetadataSourceSettings,
} from './useMetadataSourceSettings';

function MetadataSourceSettings() {
  const {
    isFetching,
    isFetched,
    error,
    hasPendingChanges,
    hasSettings,
    settings,
    isSaving,
    validationErrors,
    validationWarnings,
    saveSettings,
    updateSetting,
  } = useManageMetadataSourceSettings();

  const handleInputChange = useCallback(
    ({ name, value }: InputChanged) => {
      updateSetting(
        name as keyof MetadataSourceSettingsModel,
        value as MetadataSourceSettingsModel[keyof MetadataSourceSettingsModel]
      );
    },
    [updateSetting]
  );

  const handleSavePress = useCallback(() => {
    saveSettings();
  }, [saveSettings]);

  return (
    <SettingsPage
      title={translate('MetadataSourceSettings')}
      hasPendingChanges={hasPendingChanges}
      isSaving={isSaving}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading
            scope={translate('Settings')}
            title={translate('MetadataSource')}
          />

          {isFetching && !isFetched ? <LoadingIndicator /> : null}

          {!isFetching && error ? (
            <Alert kind={kinds.DANGER}>
              {translate('MetadataSourceSettingsLoadError')}
            </Alert>
          ) : null}

          {hasSettings && isFetched && !error ? (
            <Form
              id="metadataSourceSettings"
              validationErrors={validationErrors}
              validationWarnings={validationWarnings}
            >
              <FieldSet legend={translate('Options')}>
                <FormRow>
                  <FormLabel>
                    {translate('PreferredMetadataLanguage')}
                  </FormLabel>

                  <FormInputHelpText
                    text={translate('PreferredMetadataLanguageHelpText')}
                  />
                  <FormInput
                    type={inputTypes.LANGUAGE_SELECT}
                    name="preferredMetadataLanguage"
                    includeAny={false}
                    onChange={handleInputChange}
                    {...settings.preferredMetadataLanguage}
                  />
                </FormRow>
              </FieldSet>

              <FieldSet legend="AniDB">
                <FormRow>
                  <FormLabel>{translate('AniDbEnabled')}</FormLabel>

                  <FormInputHelpText text={translate('AniDbEnabledHelpText')} />
                  <FormInput
                    type={inputTypes.CHECK}
                    name="aniDbEnabled"
                    onChange={handleInputChange}
                    {...settings.aniDbEnabled}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AniDbAlwaysSearch')}</FormLabel>

                  <FormInputHelpText
                    text={translate('AniDbAlwaysSearchHelpText')}
                  />
                  <FormInput
                    type={inputTypes.CHECK}
                    name="aniDbAlwaysSearch"
                    onChange={handleInputChange}
                    {...settings.aniDbAlwaysSearch}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AniDbOnly')}</FormLabel>

                  <FormInputHelpText text={translate('AniDbOnlyHelpText')} />
                  <FormInput
                    type={inputTypes.CHECK}
                    name="aniDbOnly"
                    onChange={handleInputChange}
                    {...settings.aniDbOnly}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AniDbClientName')}</FormLabel>

                  <FormInputHelpText
                    text={translate('AniDbClientNameHelpText')}
                    link="https://anidb.net/software/add"
                  />
                  <FormInput
                    type={inputTypes.TEXT}
                    name="aniDbClientName"
                    onChange={handleInputChange}
                    {...settings.aniDbClientName}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AniDbClientVersion')}</FormLabel>

                  <FormInputHelpText
                    text={translate('AniDbClientVersionHelpText')}
                  />
                  <FormInput
                    type={inputTypes.NUMBER}
                    name="aniDbClientVersion"
                    min={1}
                    onChange={handleInputChange}
                    {...settings.aniDbClientVersion}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AniDbUsername')}</FormLabel>

                  <FormInputHelpText
                    text={translate('AniDbCredentialsHelpText')}
                  />
                  <FormInput
                    type={inputTypes.TEXT}
                    name="aniDbUsername"
                    onChange={handleInputChange}
                    {...settings.aniDbUsername}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AniDbPassword')}</FormLabel>

                  <FormInput
                    type={inputTypes.PASSWORD}
                    name="aniDbPassword"
                    onChange={handleInputChange}
                    {...settings.aniDbPassword}
                  />
                </FormRow>
              </FieldSet>
            </Form>
          ) : null}

          <FieldSet legend={translate('Source')}>
            <TheTvdb />
          </FieldSet>
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default MetadataSourceSettings;
