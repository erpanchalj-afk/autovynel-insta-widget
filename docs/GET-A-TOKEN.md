# How to get your Instagram token

Free, about 5 minutes. You need an Instagram Business or Creator account.

1. Open [developers.facebook.com](https://developers.facebook.com), log in and create an app of the type **Business**.
2. In the app's dashboard open **Instagram > API setup with Instagram business login**.
3. Press **Generate token** next to your account, log in to Instagram and allow what it asks for. If your account is not in the list, add it there first.
4. Copy the whole token (it starts with `IG`) and paste it into the widget.

The names in Meta's dashboard change now and then.

## What the widget uses

| Permission | For |
|---|---|
| `instagram_business_basic` | followers, reels, likes, number of comments |
| `instagram_business_manage_insights` | views, saves, new followers per day |
| `instagram_business_manage_comments` | the text of new comments in the notification list |

Without the comments permission everything else still works. The widget only reads, whatever the token allows.

## Good to know

- The widget renews an `IG` token by itself. If you do not open the widget for 60 days, make a new one.
- A Facebook token (`EA…`) also works and shows reposts too, but it is not renewed by itself.
- **Never give your token to anyone**, and never put it into an issue here.
