export const environment = {
  /** Empty so `ng serve` calls Umbraco through the dev-server proxy and the refresh cookie stays same-origin. */
  umbracoBaseUrl: '',
  /** Delivery API key for published reads. Matches Umbraco:CMS:DeliveryApi:ApiKey in Development settings. */
  deliveryApiKey: '+kjfDO17vNhWoBZf0osUDdnttIL2wkyGoQg1VfXxcm4=',
  /** Key of the "News" container document (News:ParentKey on the backend). Not a secret. */
  newsContainerKey: '7cfbb2ad-4cc7-42ed-a7b0-24e8a47ff4a9',
};
