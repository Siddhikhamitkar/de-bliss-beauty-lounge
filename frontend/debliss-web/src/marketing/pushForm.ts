import type { PushNotification, SavePushNotificationRequest, PushAudienceKind, PushLinkTarget, PushTopic } from '../api/push.ts'

/** The editor's working copy of a notification, kept as strings until it is sent to the API. */
export interface PushForm {
  title: string
  message: string
  imageUrl: string
  topic: PushTopic
  audienceKind: PushAudienceKind
  audienceCategoryIds: string[]
  audienceInactiveDays: string
  linkTarget: PushLinkTarget
  linkTargetId: string
  campaignId: string
  campaignOfferId: string
}

export const EMPTY_PUSH_FORM: PushForm = {
  title: '',
  message: '',
  imageUrl: '',
  topic: 'NewOffer',
  audienceKind: 'AllOptedIn',
  audienceCategoryIds: [],
  audienceInactiveDays: '60',
  linkTarget: 'Offers',
  linkTargetId: '',
  campaignId: '',
  campaignOfferId: '',
}

export function toForm(notification: PushNotification): PushForm {
  return {
    title: notification.title,
    message: notification.message,
    imageUrl: notification.imageUrl ?? '',
    topic: notification.topic,
    audienceKind: notification.audienceKind,
    audienceCategoryIds: notification.audienceCategoryIds,
    audienceInactiveDays: String(notification.audienceInactiveDays ?? 60),
    linkTarget: notification.linkTarget,
    linkTargetId: notification.linkTargetId ?? '',
    campaignId: notification.campaignId ?? '',
    campaignOfferId: notification.campaignOfferId ?? '',
  }
}

export function toRequest(form: PushForm): SavePushNotificationRequest {
  const orNull = (value: string) => (value.trim() === '' ? null : value.trim())
  const linkTargetId =
    form.linkTarget === 'Campaign' ? orNull(form.campaignId)
      : form.linkTarget === 'Offer' ? orNull(form.campaignOfferId)
        : null

  return {
    title: form.title.trim(),
    message: form.message.trim(),
    imageUrl: orNull(form.imageUrl),
    topic: form.topic,
    audienceKind: form.audienceKind,
    audienceCategoryIds: form.audienceKind === 'BookedCategories' ? form.audienceCategoryIds : null,
    audienceInactiveDays: form.audienceKind === 'NotVisitedFor' ? Number(form.audienceInactiveDays) || null : null,
    linkTarget: form.linkTarget,
    linkTargetId,
    campaignId: orNull(form.campaignId),
    campaignOfferId: orNull(form.campaignOfferId),
  }
}
